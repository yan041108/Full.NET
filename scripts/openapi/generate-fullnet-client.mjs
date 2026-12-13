import {
  mkdir,
  readFile,
  readdir,
  writeFile
} from 'node:fs/promises';
import path from 'node:path';
import process from 'node:process';
import { fileURLToPath } from 'node:url';

import { validateClientGenerationReadiness } from './validate-client-generation-readiness.mjs';

const scriptDirectory = path.dirname(fileURLToPath(import.meta.url));
const repositoryRoot = path.resolve(scriptDirectory, '..', '..');
const defaultInputPath = path.join(
  repositoryRoot,
  'contracts',
  'openapi',
  'fullnet-client-v1.openapi.json'
);
const defaultOutputDirectory = path.join(
  repositoryRoot,
  'packages',
  'client-contracts',
  'src',
  'generated'
);
// 会话恢复与通知状态是启动必要能力；独立入口避免业务页面的共享 SDK chunk 被提前加载。
const startupOperationIds = new Set([
  'identityGetCurrentUser', 'identityLogin', 'identityLogout',
  'identityRefreshSession', 'identityUpdatePreferredLocale', 'platformGetHostDashboardSummary',
  'notificationsGetMyInboxUnreadCount', 'notificationsMarkAllMyInboxMessagesRead',
  'notificationsMarkMyInboxMessageRead', 'notificationsSendHostInboxMessage',
  'notificationsArchiveMyInboxMessage', 'notificationsArchiveMyInboxMessages'
]);
const httpMethods = new Set([
  'delete',
  'get',
  'head',
  'options',
  'patch',
  'post',
  'put',
  'trace'
]);

export async function generateFullNetClient({
  inputPath = defaultInputPath,
  outputDirectory = defaultOutputDirectory,
  manifestPath = path.join(repositoryRoot, 'contracts', 'openapi', 'client-generation-manifest-v1.json'),
  httpModuleSpecifier = '../http.js',
  check = false
} = {}) {
  validateHttpModuleSpecifier(httpModuleSpecifier);
  const document = JSON.parse(await readFile(inputPath, 'utf8'));
  const manifest = JSON.parse(await readFile(manifestPath, 'utf8'));
  // 应用清单只能逐项声明公开操作，非法值不得静默退化为默认或扩大匿名边界。
  const publicOperationIds = manifest?.publicOperationIds === undefined ? [] : manifest.publicOperationIds;
  if (!manifest || typeof manifest !== 'object' || Array.isArray(manifest)
    || !Array.isArray(publicOperationIds)
    || publicOperationIds.some((id) => typeof id !== 'string' || !id || id !== id.trim())
    || new Set(publicOperationIds).size !== publicOperationIds.length) {
    throw new Error('公开操作清单 publicOperationIds 必须是唯一非空操作名数组。');
  }
  const violations = validateClientGenerationReadiness(document, {
    publicOperationIds
  });
  if (violations.length > 0) {
    throw new Error(`客户端 OpenAPI 未通过生成就绪门禁：\n${violations.join('\n')}`);
  }

  const files = renderGeneratedFiles(document, { httpModuleSpecifier });
  if (check) {
    await assertGeneratedFilesMatch(outputDirectory, files);
    return files;
  }

  await mkdir(outputDirectory, { recursive: true });
  await Promise.all(Object.entries(files).map(([fileName, content]) =>
    writeFile(path.join(outputDirectory, fileName), content, 'utf8')));
  return files;
}

export function renderGeneratedFiles(document, { httpModuleSpecifier = '../http.js' } = {}) {
  validateHttpModuleSpecifier(httpModuleSpecifier);
  const schemas = document.components?.schemas ?? {};
  const operations = collectOperations(document);
  const streams = collectTypedServerSentEvents(document);
  const startupOperations = operations.filter(operation => startupOperationIds.has(operation.operationId));
  const startupSchemas = referencedSchemas(startupOperations, schemas);
  return {
    'guards.generated.ts': renderGuards(schemas, operations, streams),
    'index.generated.ts': renderIndex(),
    'models.generated.ts': renderModels(schemas),
    'operations.generated.ts': renderOperations(operations, schemas, httpModuleSpecifier),
    ...(startupOperations.length === 0 ? {} : {
      'startup-guards.generated.ts': renderGuards(startupSchemas, startupOperations),
      'startup-operations.generated.ts': renderOperations(startupOperations, startupSchemas, httpModuleSpecifier, 'startup-guards.generated.js')
    })
  };
}

/** 遍历操作的静态模型引用闭包；循环引用只展开一次，沿用原响应验证与整数归一语义。 */
function referencedSchemas(operations, schemas) {
  const selected = new Map();
  function visit(value) {
    if (Array.isArray(value)) { value.forEach(visit); return; }
    if (!value || typeof value !== 'object') return;
    if (isReference(value)) {
      const name = referenceName(value);
      if (!selected.has(name) && schemas[name]) {
        selected.set(name, schemas[name]); visit(schemas[name]);
      }
    }
    Object.values(value).forEach(visit);
  }
  operations.forEach(visit);
  return Object.fromEntries([...selected].sort(([left], [right]) => compareText(left, right)));
}

function renderModels(schemas) {
  const blocks = Object.entries(schemas)
    .sort(([left], [right]) => compareText(left, right))
    .map(([name, schema]) => renderModel(name, schema));
  return generatedHeader('OpenAPI 数据模型') + blocks.join('\n\n') + '\n';
}

function renderModel(name, schema) {
  if (isObjectSchema(schema) && schema.properties) {
    const required = new Set(schema.required ?? []);
    const properties = Object.entries(schema.properties)
      .sort(([left], [right]) => compareText(left, right))
      .map(([propertyName, propertySchema]) =>
        `  readonly ${typescriptProperty(propertyName)}${required.has(propertyName) ? '' : '?'}: ${schemaType(propertySchema)};`)
      .join('\n');
    return `export interface ${name} {\n${properties}\n}`;
  }
  return `export type ${name} = ${schemaType(schema)};`;
}

function renderGuards(schemas, operations, streams = []) {
  const schemaNames = Object.keys(schemas).sort(compareText);
  const normalizedSchemas = new Set(schemaNames.filter(name => hasIntegerJsonEncoding(schemas[name], schemas)));
  const imports = schemaNames.length > 0
    ? `import type {\n${schemaNames.map(name => `  ${name}`).join(',\n')}\n} from './models.generated.js';\n\n`
    : '';
  const schemaGuards = schemaNames.flatMap(name => [
    renderReader(
      `read${name}`,
      name,
      schemas[name],
      toErrorKey(name),
      `is${name}`,
      normalizedSchemas.has(name) ? `normalize${name}IntegerJson(value)` : null
    ),
    renderPredicate(`is${name}`, name, schemas[name])
  ]);
  const inlineReaders = operations
    .filter(operation => operation.response.kind === 'json'
      && !isReference(operation.response.schema))
    .map(operation => renderReader(
      responseReaderName(operation),
      schemaType(operation.response.schema),
      operation.response.schema,
      toErrorKey(`${operation.operationId}Response`),
      null,
      integerNormalizationExpression(operation.response.schema, 'value', normalizedSchemas)
    ));
  const eventReaders = streams.map(stream => {
    const typeName = `${toPascalCase(stream.operationId)}Event`;
    return `export type ${typeName} = ${schemaType(stream.schema, true)};\n\n`
      + renderReader(`read${typeName}`, typeName, stream.schema, toErrorKey(typeName), null,
        integerNormalizationExpression(stream.schema, 'value', normalizedSchemas));
  });
  return generatedHeader('OpenAPI 运行时响应守卫')
    + imports
    + [...schemaGuards, ...inlineReaders, ...eventReaders, ...schemaNames.filter(name => normalizedSchemas.has(name)).map(name =>
      `function normalize${name}IntegerJson(value: unknown): unknown {\n`
      + `  return ${integerNormalizationExpression(schemas[name], 'value', normalizedSchemas)};\n}`)].join('\n\n')
    + '\n\n'
    + "// 统一失败关闭与错误码，避免每个生成读取器重复携带异常和返回分支。\n"
    + "function requireValidResponse(value: unknown, valid: boolean, responseKind: string): unknown {\n"
    + "  if (!valid) throw new Error('client.invalid_' + responseKind);\n"
    + "  return value;\n"
    + "}\n\n"
    + "const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;\n\n"
    + "// 服务端 Int64 可按 JSON 字符串输出；客户端仅在无精度损失时归一为既有 number 契约。\n"
    + "function normalizeWireInteger(value: unknown): unknown {\n"
    + "  if (typeof value !== 'string' || !/^-?(?:0|[1-9]\\d*)$/.test(value)) return value;\n"
    + "  const number = Number(value);\n"
    + "  return Number.isSafeInteger(number) ? number : value;\n"
    + "}\n\n"
    + "function normalizeIntegerIntersection(value: unknown, normalizers: ReadonlyArray<(value: unknown) => unknown>): unknown {\n"
    + "  for (const normalize of normalizers) value = normalize(value);\n"
    + "  return value;\n"
    + "}\n\n"
    + "function normalizeIntegerUnion(value: unknown, branches: ReadonlyArray<{ matches: (value: unknown) => boolean; normalize: (value: unknown) => unknown }>): unknown {\n"
    + "  if (branches.some(branch => branch.matches(value))) return value;\n"
    + "  for (const branch of branches) {\n"
    + "    const candidate = branch.normalize(value);\n"
    + "    if (branch.matches(candidate)) return candidate;\n"
    + "  }\n"
    + "  return value;\n"
    + "}\n\n"
    + "function isRecord(value: unknown): value is Record<string, unknown> {\n"
    + "  return typeof value === 'object' && value !== null && !Array.isArray(value);\n"
    + '}\n\n'
    + "function isJsonValue(value: unknown): boolean {\n"
    + "  if (value === null || typeof value === 'string' || typeof value === 'boolean') {\n"
    + "    return true;\n"
    + "  }\n"
    + "  if (typeof value === 'number') {\n"
    + "    return Number.isFinite(value);\n"
    + "  }\n"
    + "  if (Array.isArray(value)) {\n"
    + "    return value.every(isJsonValue);\n"
    + "  }\n"
    + "  return isRecord(value) && Object.values(value).every(isJsonValue);\n"
    + '}\n';
}

function renderReader(functionName, returnType, schema, errorKey, predicateName = null, normalization = null) {
  const normalizes = normalization !== null && normalization !== 'value';
  const valueName = normalizes ? 'normalizedValue' : 'value';
  const condition = predicateName
    ? `${predicateName}(${valueName})`
    : guardExpression(schema, valueName);
  return `export function ${functionName}(value: unknown): ${returnType} {\n`
    + (normalizes ? `  const normalizedValue = ${normalization};\n` : '')
    + `  return requireValidResponse(${valueName}, ${condition}, '${errorKey.slice('client.invalid_'.length)}') as ${returnType};\n`
    + '}';
}

function renderPredicate(functionName, returnType, schema) {
  return `function ${functionName}(value: unknown): value is ${returnType} {\n`
    + `  return ${guardExpression(schema, 'value')};\n`
    + '}';
}

function validateHttpModuleSpecifier(value) {
  // 应用可复用共享 HTTP 契约；非法引用必须在创建目录前拒绝，避免留下半成品。
  if (typeof value !== 'string' || !value || value !== value.trim() || /[\u0000-\u001f\u007f]/u.test(value)) {
    throw new Error('httpModuleSpecifier 必须是非空且不含控制字符的模块引用。');
  }
}

function renderOperations(operations, schemas, httpModuleSpecifier, guardModule = 'guards.generated.js') {
  const schemaNames = Object.keys(schemas).sort(compareText);
  const modelImports = schemaNames.length > 0
    ? `import type {\n${schemaNames.map(name => `  ${name}`).join(',\n')}\n} from './models.generated.js';\n`
    : '';
  const readerNames = [...new Set(operations
    .filter(operation => operation.response.kind === 'json')
    .map(responseReaderName))]
    .sort(compareText);
  const guardImports = readerNames.length > 0
    ? `import {\n${readerNames.map(name => `  ${name}`).join(',\n')}\n} from './${guardModule}';\n`
    : '';
  const blocks = operations.map(operation => [
    renderOperationParameters(operation),
    renderOperation(operation, schemas)
  ].join('\n\n'));
  return generatedHeader('OpenAPI 低层 HttpClient Operation')
    + `import type { HttpClient, RequestOptions } from ${httpModuleSpecifier === '../http.js' ? "'../http.js'" : JSON.stringify(httpModuleSpecifier)};\n`
    + modelImports
    + guardImports
    + '\n'
    + 'export type GeneratedJsonOperation<T> = (\n'
    + '  http: HttpClient,\n'
    + '  parameters: Readonly<Record<string, unknown>>,\n'
    + '  signal?: AbortSignal,\n'
    + '  options?: RequestOptions\n'
    + ') => Promise<T>;\n\n'
    // JSON 与无内容操作共用分派，保留可选参数省略、接收者和响应守卫语义。
    + (operations.some(operation => operation.response.kind !== 'blob') ? [
      'function requestJsonOperation(',
      '  http: HttpClient, path: string, init: RequestInit,',
      '  signal?: AbortSignal, options?: RequestOptions',
      '): Promise<unknown> {',
      '  return options === undefined',
      '    ? http.request<unknown>(path, init, signal)',
      '    : http.request<unknown>(path, init, signal, options);',
      '}',
      '',
      ''
    ].join('\n') : '')
    + blocks.join('\n\n')
    + '\n';
}

function renderOperationParameters(operation) {
  const fields = [];
  for (const parameter of operation.parameters) {
    fields.push(
      `  readonly ${typescriptProperty(parameter.name)}${parameter.required ? '' : '?'}: ${schemaType(parameter.schema)};`
    );
  }
  if (operation.request.kind === 'json') {
    fields.push(
      `  readonly body${operation.request.required ? '' : '?'}: ${schemaType(operation.request.schema)};`
    );
  } else if (operation.request.kind === 'binary') {
    fields.push(`  readonly body${operation.request.required ? '' : '?'}: Blob;`);
    if (operation.request.mediaTypes.length > 1) {
      fields.push(`  readonly contentType: ${operation.request.mediaTypes.map(type => JSON.stringify(type)).join(' | ')};`);
    }
  } else if (operation.request.kind === 'multipart') {
    const required = new Set(operation.request.schema.required ?? []);
    for (const [name, schema] of Object.entries(operation.request.schema.properties ?? {})
      .sort(([left], [right]) => compareText(left, right))) {
      fields.push(
        `  readonly ${typescriptProperty(name)}${required.has(name) ? '' : '?'}: ${schemaType(schema)};`
      );
    }
  }
  return `export interface ${operationParametersName(operation)} {\n${fields.join('\n')}\n}`;
}

function renderOperation(operation, schemas) {
  const returnType = operation.response.kind === 'blob'
    ? 'Blob'
    : operation.response.kind === 'void'
      ? 'void'
      : schemaType(operation.response.schema);
  const lines = [
    `export async function ${operation.operationId}(`,
    '  http: HttpClient,',
    `  parameters: ${operationParametersName(operation)},`,
    '  signal?: AbortSignal,',
    '  options?: RequestOptions',
    `): Promise<${returnType}> {`
  ];
  lines.push(...renderPath(operation));
  lines.push(...renderRequestInitialization(operation, schemas));
  const headerParameters = operation.parameters.filter(parameter => parameter.in === 'header');
  if (headerParameters.length > 0) {
    lines.push('  const headers = new Headers(init.headers);');
    for (const parameter of headerParameters) {
      const access = `parameters[${JSON.stringify(parameter.name)}]`;
      lines.push(`  if (${access} !== undefined) headers.set(${JSON.stringify(parameter.name)}, String(${access}));`);
    }
    lines.push('  init.headers = headers;');
  }
  if (operation.response.kind === 'blob') {
    lines.push('  return options === undefined');
    lines.push('    ? await http.requestBlob(path, init, signal)');
    lines.push('    : await http.requestBlob(path, init, signal, options);');
  } else if (operation.response.kind === 'void') {
    // 不返回自定义 HttpClient 的意外正文，保持既有 Promise<void> 的运行时结果。
    lines.push('  await requestJsonOperation(http, path, init, signal, options);');
  } else {
    lines.push('  const value = await requestJsonOperation(http, path, init, signal, options);');
    lines.push(`  return ${responseReaderName(operation)}(value);`);
  }
  lines.push('}');
  return lines.join('\n');
}

function renderPath(operation) {
  const template = operation.path.replace(/\{([^}]+)\}/gu, (_, name) =>
    `\${encodeURIComponent(String(parameters.${typescriptProperty(name)}))}`);
  const queryParameters = operation.parameters.filter(parameter => parameter.in === 'query');
  if (queryParameters.length === 0) {
    return [`  const path = \`${template}\`;`];
  }
  const lines = ['  const query = new URLSearchParams();'];
  for (const parameter of queryParameters) {
    const access = `parameters.${typescriptProperty(parameter.name)}`;
    // OpenAPI form 数组默认逐项发送同名键，ASP.NET Core 依此绑定 Guid[]。
    if (parameter.schema.type === 'array' && parameter.explodedForm) {
      lines.push(`  for (const item of ${access}${parameter.required ? '' : ' ?? []'}) {`);
      lines.push(`    query.append('${parameter.name}', String(item));`);
      lines.push('  }');
      continue;
    }
    if (parameter.required) {
      lines.push(`  query.set('${parameter.name}', String(${access}));`);
    } else {
      lines.push(`  if (${access} !== undefined) {`);
      lines.push(`    query.set('${parameter.name}', String(${access}));`);
      lines.push('  }');
    }
  }
  lines.push(`  const path = query.size === 0 ? \`${template}\` : \`${template}?\${query.toString()}\`;`);
  return lines;
}

function renderRequestInitialization(operation, schemas) {
  const method = operation.method.toUpperCase();
  if (operation.request.kind === 'binary') {
    // 原始文件正文不得经过 JSON 或 multipart 编码，重试仍复用可重读的 Blob。
    const mediaType = operation.request.mediaTypes.length > 1
      ? 'parameters.contentType' : JSON.stringify(operation.request.mediaTypes[0]);
    const headers = `{ 'content-type': ${mediaType} }`;
    return [
      '  const init: RequestInit = {',
      `    method: '${method}',`,
      `    headers: ${operation.request.required ? headers : `parameters.body === undefined ? undefined : ${headers}`},`,
      '    body: parameters.body',
      '  };'
    ];
  }
  if (operation.request.kind === 'multipart') {
    const lines = ['  const body = new FormData();'];
    const required = new Set(operation.request.schema.required ?? []);
    for (const [name, schema] of Object.entries(operation.request.schema.properties ?? {})
      .sort(([left], [right]) => compareText(left, right))) {
      const access = `parameters.${typescriptProperty(name)}`;
      if (isBinaryArraySchema(schema, schemas)) {
        const loop = [
          `  for (const file of ${access}) {`,
          `    body.append('${name}', file);`,
          '  }'
        ];
        if (!required.has(name)) {
          lines.push(`  if (${access} !== undefined) {`);
          lines.push(...loop.map(line => `  ${line}`));
          lines.push('  }');
        } else {
          lines.push(...loop);
        }
        continue;
      }
      const appendValue = isBinarySchema(schema, schemas) ? access : `String(${access})`;
      if (!required.has(name)) {
        lines.push(`  if (${access} !== undefined) {`);
        lines.push(`    body.append('${name}', ${appendValue});`);
        lines.push('  }');
      } else {
        lines.push(`  body.append('${name}', ${appendValue});`);
      }
    }
    lines.push(`  const init: RequestInit = { method: '${method}', body };`);
    return lines;
  }
  if (operation.request.kind === 'json') {
    return [
      '  const init: RequestInit = {',
      `    method: '${method}',`,
      "    headers: { 'content-type': 'application/json' },",
      '    body: JSON.stringify(parameters.body)',
      '  };'
    ];
  }
  if (operation.response.kind === 'blob') {
    return [
      '  const init: RequestInit = {',
      `    method: '${method}',`,
      "    headers: { accept: 'application/octet-stream' }",
      '  };'
    ];
  }
  return [`  const init: RequestInit = { method: '${method}' };`];
}

function renderIndex() {
  return generatedHeader('OpenAPI 客户端唯一公开入口')
    + "export * from './models.generated.js';\n"
    + "export * from './guards.generated.js';\n"
    + "export * from './operations.generated.js';\n";
}

/** 只从显式的 OpenAPI 3.2 事件契约生成读取器，不猜测事件名称或载荷类型。 */
function collectTypedServerSentEvents(document) {
  const streams = [];
  for (const pathItem of Object.values(document.paths ?? {})) {
    for (const [method, operation] of Object.entries(pathItem)) {
      if (!httpMethods.has(method) || !operation.operationId) continue;
      const schema = operation.responses?.['200']?.content?.['text/event-stream']?.itemSchema;
      if (schema) streams.push({ operationId: operation.operationId, schema });
    }
  }
  return streams.sort((left, right) => compareText(left.operationId, right.operationId));
}

function collectOperations(document) {
  const operations = [];
  for (const [endpointPath, pathItem] of Object.entries(document.paths ?? {})) {
    for (const [method, operation] of Object.entries(pathItem)) {
      if (!httpMethods.has(method)) {
        continue;
      }
      const response = describeResponse(operation.responses, {
        path: endpointPath,
        operationId: operation.operationId,
        security: operation.security
      });
      // SSE 仍由手写流式客户端消费；生成器只产出 JSON/Blob/204 Operation。
      if (response.kind === 'sse') {
        continue;
      }
      operations.push({
        operationId: operation.operationId,
        method,
        path: endpointPath,
        parameters: (operation.parameters ?? []).map(parameter => ({
          in: parameter.in,
          name: parameter.name,
          required: parameter.required === true,
          explodedForm: (parameter.style ?? 'form') === 'form' && parameter.explode !== false,
          schema: parameter.schema
        })),
        request: describeRequest(operation.requestBody, document.components?.schemas ?? {}),
        response
      });
    }
  }
  return operations.sort((left, right) => compareText(left.operationId, right.operationId));
}

function describeRequest(requestBody, schemas) {
  if (!requestBody) {
    return { kind: 'none' };
  }
  const content = requestBody.content ?? {};
  if (content['application/json']) {
    return {
      kind: 'json',
      required: requestBody.required === true,
      schema: content['application/json'].schema
    };
  }
  if (content['multipart/form-data']) {
    return {
      kind: 'multipart',
      required: requestBody.required === true,
      schema: multipartObjectSchema(content['multipart/form-data'].schema, schemas)
    };
  }
  const mediaTypes = Object.keys(content).sort(compareText);
  if (mediaTypes.length > 0 && mediaTypes.every(type => isBinarySchema(content[type].schema, schemas))) {
    return { kind: 'binary', required: requestBody.required === true, mediaTypes };
  }
  throw new Error('客户端生成器遇到不支持的 requestBody media type。');
}

/** ASP.NET 多表单参数通过 allOf 导出；必须合并字段和必填约束，不能生成空 FormData。 */
function multipartObjectSchema(schema, schemas, references = new Set()) {
  if (isReference(schema)) {
    const name = referenceName(schema);
    if (references.has(name) || !schemas[name]) throw new Error('multipart Schema 引用无效或循环。');
    return multipartObjectSchema(schemas[name], schemas, new Set([...references, name]));
  }
  if (!schema || schema.oneOf || schema.anyOf) throw new Error('multipart 需要确定的对象 Schema。');
  const properties = { ...schema.properties };
  const required = new Set(schema.required ?? []);
  for (const part of schema.allOf ?? []) {
    const child = multipartObjectSchema(part, schemas, references);
    for (const [name, value] of Object.entries(child.properties)) {
      if (properties[name] && JSON.stringify(properties[name]) !== JSON.stringify(value))
        throw new Error(`multipart 字段定义冲突：${name}`);
      properties[name] = value;
    }
    for (const name of child.required) required.add(name);
  }
  if (Object.keys(properties).length === 0) throw new Error('multipart Schema 不得缺少可编码字段。');
  return { type: 'object', properties, required: [...required] };
}

function describeResponse(responses, context = {}) {
  const [status, response] = Object.entries(responses)
    .filter(([candidate]) => /^2\d\d$/u.test(candidate))
    .sort(([left], [right]) => left.localeCompare(right, 'en'))[0] ?? [];
  if (!response) {
    throw new Error('客户端生成器未找到 2xx 响应。');
  }
  if (status === '204') {
    return { kind: 'void' };
  }
  const content = response.content ?? {};
  if (isBlobSuccessContent(content)) {
    return { kind: 'blob' };
  }
  if (content['text/event-stream'] || isInferredStreamResponse(context, content)) {
    return { kind: 'sse' };
  }
  if (isInferredEmptySuccessResponse(context, content)) {
    return { kind: 'void' };
  }
  const json = Object.entries(content).find(([mediaType]) =>
    mediaType === 'application/json' || mediaType.endsWith('+json'))?.[1];
  if (json?.schema && isStreamSchemaReference(json.schema)) {
    return { kind: 'blob' };
  }
  if (!json?.schema) {
    throw new Error(`客户端生成器不支持成功响应 ${status} 的 media type。`);
  }
  return { kind: 'json', schema: json.schema };
}

function isStreamSchemaReference(schema) {
  return isReference(schema) && referenceName(schema) === 'Stream';
}

function isInferredStreamResponse(context, content) {
  if (Object.keys(content).length > 0) {
    return false;
  }
  const path = context.path ?? '';
  const operationId = context.operationId ?? '';
  return path.includes('/stream')
    || /Stream/u.test(operationId);
}

function isInferredEmptySuccessResponse(context, content) {
  if (Object.keys(content).length > 0) {
    return false;
  }
  return Array.isArray(context.security) && context.security.length === 0;
}

function isBlobSuccessContent(content) {
  // 工作簿下载、预览 PDF 与 octet-stream 都走认证 Blob 客户端，避免生成器把非 JSON 成功响应当成失败。
  return Object.keys(content).some(mediaType =>
    mediaType === 'application/octet-stream'
    || mediaType === 'application/pdf'
    || mediaType === 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');
}

function responseReaderName(operation) {
  return isReference(operation.response.schema)
    ? `read${referenceName(operation.response.schema)}`
    : `read${toPascalCase(operation.operationId)}Response`;
}

function operationParametersName(operation) {
  return `${toPascalCase(operation.operationId)}Parameters`;
}

function schemaType(schema, expandObjects = false) {
  if (isReference(schema)) {
    return referenceName(schema);
  }
  if (isUnconstrainedJsonSchema(schema)) {
    return 'unknown';
  }
  if (Array.isArray(schema.oneOf)) {
    return schema.oneOf.map(item => schemaType(item, expandObjects)).join(' | ');
  }
  if (Array.isArray(schema.anyOf)) {
    return schema.anyOf.map(item => schemaType(item, expandObjects)).join(' | ');
  }
  if (Array.isArray(schema.allOf)) {
    return schema.allOf.map(item => schemaType(item, expandObjects)).join(' & ');
  }
  const types = effectiveTypes(schema);
  if (types.length > 1) {
    return [...new Set(types.map(type => schemaType({ ...schema, type }, expandObjects)))]
      .join(' | ');
  }
  const type = types[0];
  if (type === 'null') {
    return 'null';
  }
  if (type === 'string') {
    if (schema.format === 'binary') {
      return 'Blob';
    }
    if (Array.isArray(schema.enum) && schema.enum.length > 0) {
      return schema.enum.map(value => JSON.stringify(value)).join(' | ');
    }
    return 'string';
  }
  if (type === 'integer' || type === 'number') {
    return 'number';
  }
  if (type === 'boolean') {
    return 'boolean';
  }
  if (type === 'array') {
    return `Array<${schemaType(schema.items, expandObjects)}>`;
  }
  if (type === 'object' || schema.properties || schema.additionalProperties) {
    if (expandObjects && schema.properties) {
      const required = new Set(schema.required ?? []);
      return `{ ${Object.entries(schema.properties).sort(([a], [b]) => compareText(a, b))
        .map(([name, property]) => `readonly ${typescriptProperty(name)}${required.has(name) ? '' : '?'}: ${schemaType(property, true)};`).join(' ')} }`;
    }
    return 'Readonly<Record<string, unknown>>';
  }
  throw new Error(`客户端生成器不支持 Schema：${JSON.stringify(schema)}`);
}

function guardExpression(schema, valueExpression) {
  if (isReference(schema)) {
    return `is${referenceName(schema)}(${valueExpression})`;
  }
  if (isUnconstrainedJsonSchema(schema)) {
    return `isJsonValue(${valueExpression})`;
  }
  if (Array.isArray(schema.allOf)) {
    return schema.allOf
      .map(item => `(${guardExpression(item, valueExpression)})`)
      .join(' && ');
  }
  const combination = schema.oneOf ?? schema.anyOf;
  if (Array.isArray(combination)) {
    return combination
      .map(item => `(${guardExpression(item, valueExpression)})`)
      .join(' || ');
  }
  const types = effectiveTypes(schema);
  if (types.length > 1) {
    return types
      .map(type => `(${guardExpression({ ...schema, type }, valueExpression)})`)
      .join(' || ');
  }
  const type = types[0];
  if (type === 'null') {
    return `${valueExpression} === null`;
  }
  if (type === 'string') {
    if (schema.format === 'binary') {
      return `${valueExpression} instanceof Blob`;
    }
    if (schema.format === 'uuid') {
      return `typeof ${valueExpression} === 'string' && guidPattern.test(${valueExpression})`;
    }
    if (Array.isArray(schema.enum) && schema.enum.length > 0) {
      return `typeof ${valueExpression} === 'string' && [${schema.enum.map(value => JSON.stringify(value)).join(', ')}].includes(${valueExpression})`;
    }
    // 浮点数字字符串执行服务器模式约束，但保留原表示，不归一金额或普通字符串。
    if (['double', 'float'].includes(schema.format) && typeof schema.pattern === 'string') {
      return `typeof ${valueExpression} === 'string' && new RegExp(${JSON.stringify(schema.pattern)}).test(${valueExpression}) && Number.isFinite(Number(${valueExpression}))`;
    }
    return `typeof ${valueExpression} === 'string'`;
  }
  if (type === 'integer') {
    // Number 的静态谓词不强转类型，已拒绝字符串、装箱值与非有限数，避免重复输出类型判断。
    return `Number.isSafeInteger(${valueExpression})`;
  }
  if (type === 'number') {
    return `Number.isFinite(${valueExpression})`;
  }
  if (type === 'boolean') {
    return `typeof ${valueExpression} === 'boolean'`;
  }
  if (type === 'array') {
    const itemName = `item${Math.abs(valueExpression.length)}`;
    return `Array.isArray(${valueExpression}) && ${valueExpression}.every(${itemName} => ${guardExpression(schema.items, itemName)})`;
  }
  if (type === 'object' || schema.properties || schema.additionalProperties) {
    const required = new Set(schema.required ?? []);
    const properties = Object.entries(schema.properties ?? {})
      .sort(([left], [right]) => compareText(left, right))
      .map(([name, propertySchema]) => {
        const access = `${valueExpression}[${JSON.stringify(name)}]`;
        const expression = guardExpression(propertySchema, access);
        return required.has(name)
          ? `(${expression})`
          : `(${access} === undefined || (${expression}))`;
      });
    return [`isRecord(${valueExpression})`, ...properties].join(' && ');
  }
  throw new Error(`客户端生成器无法生成 Schema guard：${JSON.stringify(schema)}`);
}

function effectiveTypes(schema) {
  const source = Array.isArray(schema.type)
    ? [...schema.type]
    : schema.type
      ? [schema.type]
      : schema.properties || schema.additionalProperties
        ? ['object']
        // 运行时 OpenAPI 可只提供字符串 enum；仍生成闭合联合与成员校验，不能退化为任意字符串。
        : Array.isArray(schema.enum) && schema.enum.length > 0 && schema.enum.every(value => typeof value === 'string')
          ? ['string']
          : [];
  if (source.includes('integer')
    && source.includes('string')
    && typeof schema.pattern === 'string'
    && schema.pattern.includes('\\d')) {
    return source.filter(type => type !== 'string');
  }
  return source;
}

// 只处理 Schema 明确声明的整数字符串，不转换金额、普通字符串或原始响应对象。
function isIntegerJsonEncoding(schema) {
  return Array.isArray(schema?.type) && schema.type.includes('integer') && schema.type.includes('string')
    && typeof schema.pattern === 'string' && schema.pattern.includes('\\d');
}

function hasIntegerJsonEncoding(schema, schemas, ancestors = new Set()) {
  if (isIntegerJsonEncoding(schema)) return true;
  if (isReference(schema)) {
    const name = referenceName(schema);
    return !ancestors.has(name) && hasIntegerJsonEncoding(schemas[name], schemas, new Set([...ancestors, name]));
  }
  return [...Object.values(schema?.properties ?? {}), schema?.items,
    ...(schema?.allOf ?? []), ...(schema?.oneOf ?? []), ...(schema?.anyOf ?? [])]
    .some(child => child && hasIntegerJsonEncoding(child, schemas, ancestors));
}

function integerNormalizationExpression(schema, value, normalizedSchemas) {
  if (isIntegerJsonEncoding(schema)) return `normalizeWireInteger(${value})`;
  if (isReference(schema)) {
    const name = referenceName(schema);
    return normalizedSchemas.has(name) ? `normalize${name}IntegerJson(${value})` : value;
  }
  if (Array.isArray(schema.allOf)) {
    const normalizers = schema.allOf.map(child => `(value: unknown) => ${integerNormalizationExpression(child, 'value', normalizedSchemas)}`);
    return `normalizeIntegerIntersection(${value}, [${normalizers.join(', ')}])`;
  }
  const union = schema.oneOf ?? schema.anyOf;
  if (Array.isArray(union)) {
    const branches = union.map(child => `{ matches: (value: unknown) => ${guardExpression(child, 'value')}, `
      + `normalize: (value: unknown) => ${integerNormalizationExpression(child, 'value', normalizedSchemas)} }`);
    return `normalizeIntegerUnion(${value}, [${branches.join(', ')}])`;
  }
  if (schema.items) {
    const item = `item${value.length}`;
    const normalized = integerNormalizationExpression(schema.items, item, normalizedSchemas);
    return normalized === item ? value : `(Array.isArray(${value}) ? ${value}.map((${item}: unknown) => ${normalized}) : ${value})`;
  }
  const properties = Object.entries(schema.properties ?? {}).sort(([left], [right]) => compareText(left, right))
    .map(([key, child]) => {
      const access = `${value}[${JSON.stringify(key)}]`;
      const normalized = integerNormalizationExpression(child, access, normalizedSchemas);
      // 可选字段缺失时继续缺失；计算属性名也避免 __proto__ 被解释为对象原型设置。
      return normalized === access ? null
        : `...(Object.hasOwn(${value}, ${JSON.stringify(key)}) ? { [${JSON.stringify(key)}]: ${normalized} } : {})`;
    }).filter(Boolean);
  return properties.length === 0 ? value : `(isRecord(${value}) ? { ...${value}, ${properties.join(', ')} } : ${value})`;
}

function isUnconstrainedJsonSchema(schema) {
  return schema !== null
    && typeof schema === 'object'
    && Object.keys(schema).length === 0;
}

function isObjectSchema(schema) {
  return effectiveTypes(schema).includes('object');
}

function isReference(schema) {
  return typeof schema?.$ref === 'string';
}

function isBinarySchema(schema, schemas) {
  if (isReference(schema)) {
    const referencedSchema = schemas[referenceName(schema)];
    return referencedSchema !== undefined && isBinarySchema(referencedSchema, schemas);
  }
  return effectiveTypes(schema).includes('string') && schema.format === 'binary';
}

function isBinaryArraySchema(schema, schemas) {
  // 批量上传需要逐个 append 文件字段，禁止把 File[] 序列化成 String(array)。
  if (isReference(schema)) {
    const referencedSchema = schemas[referenceName(schema)];
    return referencedSchema !== undefined && isBinaryArraySchema(referencedSchema, schemas);
  }
  return effectiveTypes(schema).includes('array') && isBinarySchema(schema.items, schemas);
}

function referenceName(schema) {
  return decodeURIComponent(schema.$ref.split('/').at(-1));
}

function typescriptProperty(name) {
  return /^[A-Za-z_$][A-Za-z0-9_$]*$/u.test(name) ? name : JSON.stringify(name);
}

function toPascalCase(value) {
  return value.length === 0 ? value : value[0].toUpperCase() + value.slice(1);
}

function toErrorKey(value) {
  return `client.invalid_${value
    .replace(/([a-z0-9])([A-Z])/gu, '$1_$2')
    .replace(/[^A-Za-z0-9]+/gu, '_')
    .toLowerCase()}`;
}

function generatedHeader(subject) {
  return `// 此文件由 OpenAPI 快照确定性生成，禁止手工修改。\n// 内容：${subject}。\n\n`;
}

async function assertGeneratedFilesMatch(outputDirectory, expectedFiles) {
  let actualNames;
  try {
    actualNames = (await readdir(outputDirectory))
      .filter(fileName => fileName.endsWith('.generated.ts'))
      .sort(compareText);
  } catch (error) {
    if (error?.code === 'ENOENT') {
      throw new Error('客户端生成目录不存在；请先执行不带 --check 的生成命令。');
    }
    throw error;
  }
  if (JSON.stringify(actualNames) !== JSON.stringify(Object.keys(expectedFiles).sort(compareText))) {
    throw new Error('客户端生成文件清单漂移。');
  }
  for (const [fileName, expected] of Object.entries(expectedFiles)) {
    const actual = await readFile(path.join(outputDirectory, fileName), 'utf8');
    if (normalizeLineEndings(actual) !== normalizeLineEndings(expected)) {
      throw new Error(`客户端生成文件漂移：${fileName}。`);
    }
  }
}

function normalizeLineEndings(value) {
  return value.replace(/\r\n?/gu, '\n');
}

function parseArguments(args) {
  const options = {
    inputPath: defaultInputPath,
    outputDirectory: defaultOutputDirectory,
    check: false
  };
  for (let index = 0; index < args.length; index += 1) {
    const argument = args[index];
    if (argument === '--check') {
      options.check = true;
    } else if (argument === '--input') {
      options.inputPath = path.resolve(args[index + 1] ?? '');
      index += 1;
    } else if (argument === '--output') {
      options.outputDirectory = path.resolve(args[index + 1] ?? '');
      index += 1;
    } else if (argument === '--manifest') {
      const value = args[index + 1];
      if (!value || value.startsWith('--')) throw new Error('--manifest 缺少文件路径。');
      options.manifestPath = path.resolve(value);
      index += 1;
    } else if (argument === '--http-module') {
      const value = args[index + 1];
      if (!value || value.startsWith('--')) throw new Error('--http-module 缺少模块引用。');
      options.httpModuleSpecifier = value;
      index += 1;
    } else {
      throw new Error(`未知参数：${argument}`);
    }
  }
  return options;
}

function compareText(left, right) {
  return left.localeCompare(right, 'en');
}

const isCli = process.argv[1]
  && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (isCli) {
  try {
    const options = parseArguments(process.argv.slice(2));
    await generateFullNetClient(options);
    process.stdout.write(options.check
      ? '客户端 OpenAPI 生成产物零漂移。\n'
      : `已生成客户端 OpenAPI 产物：${options.outputDirectory}\n`);
  } catch (error) {
    console.error(error instanceof Error ? error.message : String(error));
    process.exitCode = 1;
  }
}
