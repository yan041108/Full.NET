import { randomUUID } from 'node:crypto';
import { writeFileSync } from 'node:fs';
import { setTimeout as sleep } from 'node:timers/promises';
import { PrintingBrowserAcceptanceError } from './application-printing-browser-lifecycle.mjs';

class AcceptanceError extends Error {}
const ensure = (condition, message) => { if (!condition) throw new AcceptanceError(message); };
const identifier = value => ensure(typeof value==='string' && /^[0-9a-f]{8}-[0-9a-f]{4}-7[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/iu.test(value),'response identifier invalid');

// 从应用自己的正式入口验证输出；凭据和查询值只留在内存，报告不保存响应正文。
export async function verifyEnterpriseDataOutputHttp(baseUrl, {hostAccessToken,tenantId,externalDataSource,loginHost,verifyWorkbook,logPath,signal,businessRecordId,verifyPrintingBrowser,request=fetch}) {
 const evidence={completed:false,responses:[],reporting:{completed:false},printing:{completed:false}};
 let stage='configuration'; let token=hostAccessToken;
 const send=async(name,path,method='GET',body,status=200,accessToken=token,binary=false,csrfToken=undefined)=>{
  stage=name;
  const headers={Origin:'http://localhost'};
  if(accessToken) headers.Authorization='Bearer '+accessToken;
  if(csrfToken!==undefined) { headers.Cookie='fullnet-csrf='+csrfToken; headers['X-CSRF-Token']=csrfToken; }
  if(body!==undefined) headers['Content-Type']='application/json';
  const response=await request(baseUrl+path,{method,headers,body:body===undefined?undefined:JSON.stringify(body),redirect:'error',
   signal:signal?AbortSignal.any([signal,AbortSignal.timeout(15_000)]):AbortSignal.timeout(15_000)});
  evidence.responses.push({stage:name,status:response.status});
  ensure(response.status===status,name+': unexpected HTTP '+response.status);
  if(binary) {
   ensure(response.headers.get('Content-Type')?.split(';')[0]==='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',name+': invalid workbook content type');
   const bytes=new Uint8Array(await response.arrayBuffer());
   ensure(bytes.length>0 && bytes.length<=4*1024*1024,name+': invalid workbook size');
   return bytes;
  }
  try {return await response.json();} catch {throw new AcceptanceError(name+': invalid JSON response');}
 };
 try {
  ensure(typeof token==='string' && token.trim(),'Host session is required');
  identifier(tenantId);
  ensure(typeof loginHost==='function' && typeof verifyWorkbook==='function','output verification callbacks are required');
  ensure(externalDataSource?.providerKey==='sql_server','reviewed SQL Server external source is required');
  const group=await send('group','/api/v1/reporting/groups','POST',{parentId:null,name:'Output acceptance',sortOrder:10,isEnabled:true},201);
  identifier(group.id);
  const source=await send('source','/api/v1/reporting/data-sources','POST',{...externalDataSource,tenantId:null,name:'Owned output fixture',isEnabled:true},201);
  identifier(source.id);
  const definition=await send('definition','/api/v1/reporting/definitions','POST',{groupId:group.id,dataSourceId:source.id,
   definitionKey:'output_'+randomUUID().replaceAll('-',''),name:'Output acceptance',description:null,
   queryPortKey:'reporting.database_engine_version',parameterSchema:[],layoutConfigJson:'{}',isEnabled:true},201);
  identifier(definition.id);
  const root='/api/v1/reporting/definitions/'+definition.id;
  const first=await send('publish-first',root+'/publish','POST',{changeNote:'Frozen output',version:definition.version});
  ensure(first.definitionId===definition.id && first.versionNumber===1,'published version mismatch');
  const draft=await send('draft',root);
  const second=await send('publish-second',root+'/publish','POST',{changeNote:'Unassigned version',version:draft.version});
  ensure(second.versionNumber===2,'second published version mismatch');
  const grant=root+'/versions/1/tenant-grants/'+tenantId;
  ensure(await send('grant',grant,'PUT')===true,'version grant failed');

  // Host 管理草稿与精确授权；租户通过独立发布入口读取冻结版本。
  const template=await send('printing-create','/api/v1/printing/templates','POST',{templateKey:'output_'+randomUUID().replaceAll('-',''),name:'Tenant output card',
   formSchemaKey:'printing.tenant_profile_card',layoutHtml:'<article>{{tenantName}} / {{tenantCode}}</article><script>window.outputUnsafe=true</script>',isEnabled:true},201);
  identifier(template.id);
  const printRoot='/api/v1/printing/templates/'+template.id;
  const published=await send('printing-publish',printRoot+'/publish','POST',{changeNote:'Frozen tenant card',version:template.version});
  ensure(published.templateId===template.id && published.versionNumber===1,'printing published version mismatch');
  ensure(typeof published.layoutHtml==='string' && !/<script\b|outputUnsafe/iu.test(published.layoutHtml),'printing published HTML invalid');
  const printGrant=printRoot+'/versions/1/tenant-grants/'+tenantId;
  ensure(await send('printing-grant',printGrant,'PUT')===true,'printing version grant failed');
  evidence.printing={status:'tenant-published-preview-pending',templateId:template.id,versionNumber:1,hostPublished:true,scriptsRemovedAtPublish:true};
  let businessTemplate; let businessPrintGrant;
  if (businessRecordId) {
   identifier(businessRecordId);
   businessTemplate=await send('business-printing-create','/api/v1/printing/templates','POST',{
    templateKey:'business_'+randomUUID().replaceAll('-',''),name:'Enterprise request print',formSchemaKey:'enterprise_request.request_summary',
    layoutHtml:'<article><h1>Enterprise request</h1><p>{{requestNumber}}</p><p>{{title}}</p><p>{{status}}</p><p>{{totalAmount}}</p></article>',isEnabled:true},201);
   identifier(businessTemplate.id);
   const businessPublished=await send('business-printing-publish','/api/v1/printing/templates/'+businessTemplate.id+'/publish','POST',{changeNote:'Frozen request',version:businessTemplate.version});
   ensure(businessPublished.versionNumber===1,'business printing published version mismatch');
   businessPrintGrant='/api/v1/printing/templates/'+businessTemplate.id+'/versions/1/tenant-grants/'+tenantId;
   ensure(await send('business-printing-grant',businessPrintGrant,'PUT')===true,'business printing grant failed');
  }
  // 第一方 ClientId 由服务端固定，默认每客户端单会话；另建最小权限用户，避免重新登录同一 admin 撤销租户会话。
  const revokerCredentials={username:'revoke_'+randomUUID().replaceAll('-',''),password:'Init!'+randomUUID()+'A9'};
  const revokerRole=await send('revoker-role','/api/v1/identity/roles','POST',{code:'revoke-'+randomUUID().replaceAll('-',''),name:'Owned output revoker'},201);
  identifier(revokerRole.id);
  const permissions=['reporting.definitions.grant_tenants','printing.templates.read','printing.templates.grant_tenants'];
  const assigned=await send('revoker-permissions','/api/v1/identity/roles/'+revokerRole.id+'/permissions','PUT',{permissionCodes:permissions,version:revokerRole.version});
  ensure(assigned.permissionCodes?.length===permissions.length && permissions.every(permission=>assigned.permissionCodes.includes(permission)),'revoker permissions mismatch');
  const revokerUser=await send('revoker-user','/api/v1/identity/users','POST',{...revokerCredentials,displayName:'Owned output revoker'},201);
  identifier(revokerUser.id);
  const rolePath='/api/v1/identity/users/'+revokerUser.id+'/roles';
  const roleSnapshot=await send('revoker-role-snapshot',rolePath);
  const roles=await send('revoker-assign-role',rolePath,'PUT',{roleIds:[revokerRole.id],version:roleSnapshot.version});
  ensure(roles.userId===revokerUser.id && roles.roleIds?.length===1 && roles.roleIds[0]===revokerRole.id,'revoker role binding mismatch');
  stage='revoker-login'; const revokerSession=await loginHost(revokerCredentials);
  let revoker=revokerSession?.accessToken;
  ensure(typeof revokerSession?.csrfToken==='string' && /^[A-Za-z0-9_-]{1,256}$/u.test(revokerSession.csrfToken),'revoker CSRF session missing');
  ensure(typeof revoker==='string' && revoker.trim(),'fresh revoker Host session missing');
  // 管理员创建的账号必须走正式自助改密，再使用轮换后的 Host access token。
  const changed=await send('revoker-password','/api/v1/me/password','POST',{currentPassword:revokerCredentials.password,newPassword:'Changed!'+randomUUID()+'A9'},200,revoker,false,revokerSession.csrfToken);
  ensure(typeof changed.accessToken==='string' && changed.accessToken.trim(),'revoker password rotation session missing');
  revoker=changed.accessToken;
  const switched=await send('tenant-context','/api/v1/tenancy/context','PUT',{tenantId});
  ensure(switched.context?.tenantId===tenantId && typeof switched.accessToken==='string' && switched.accessToken.trim(),'tenant context mismatch');
  // 切换后不能复用旧 Host scope；不同用户的 Host 会话稍后撤销授权，不使当前 Tenant 会话失效。
  token=switched.accessToken;
  const reportCatalog='/api/v1/reporting/published-definitions?nameContains=Output%20acceptance&pageSize=100';
  const catalog=await send('catalog',reportCatalog);
  ensure(Array.isArray(catalog.items) && catalog.total===catalog.items.length,'catalog page incomplete');
  const visible=catalog.items.filter(item=>item.id===definition.id);
  ensure(visible.length===1 && visible[0].versionNumber===1,'catalog version mismatch');
  ensure(!/"(?:passwordProtected|password|username|serverHost|connectionString)"/iu.test(JSON.stringify(catalog)),'catalog leaked connection configuration');
  await send('draft-denied','/api/v1/reporting/definitions','GET',undefined,403);
  const execution=await send('execute',root+'/execute','POST',{versionNumber:null,parameters:[]});
  ensure(execution.definitionId===definition.id && execution.versionNumber===1,'execution version mismatch');
  ensure(execution.columns?.length===1 && execution.columns[0].columnKey==='EngineVersion','execution columns mismatch');
  ensure(execution.rows?.length===1,'external query row missing');
  const engine=execution.rows[0].values?.EngineVersion;
  ensure(typeof engine==='string' && /^\d+\.\d+\.\d+(?:\.\d+)?$/u.test(engine),'external query row invalid');
  await send('ungranted-version-denied',root+'/execute','POST',{versionNumber:2,parameters:[]},404);
  await send('anonymous-execute-denied',root+'/execute','POST',{versionNumber:1,parameters:[]},401,null);
  const exported=await send('export','/api/v1/reporting/export-tasks','POST',{definitionId:definition.id,formatKey:'excel',versionNumber:null,parameters:[]},201);
  identifier(exported.id);
  ensure(exported.definitionId===definition.id && exported.versionNumber===1,'export definition or version mismatch');
  ensure(exported.statusKey==='queued' && exported.rowCount===0,'export did not enter the queue');
  // 独立 Worker 完成导出后，以可信 Tenant 会话读回同一任务与冻结版本。
  const exportPath='/api/v1/reporting/export-tasks/'+exported.id;
  const exportDeadline=performance.now()+90_000;
  for (;;) {
   const detail=await send('export-read',exportPath);
   ensure(detail.id===exported.id && detail.definitionId===definition.id && detail.versionNumber===1,'export task identity mismatch');
   if (detail.statusKey==='succeeded') {
    ensure(detail.rowCount===1,'export task row count mismatch');
    break;
   }
   ensure(['queued','processing'].includes(detail.statusKey),'export did not complete successfully');
   ensure(performance.now()<exportDeadline,'export completion timeout');
   await sleep(500,undefined,{signal});
  }
  const download=exportPath+'/download';
  const bytes=await send('download',download,'GET',undefined,200,token,true);
  stage='workbook';
  let workbook;
  try {workbook=await verifyWorkbook(bytes,engine);} catch {throw new AcceptanceError('workbook verification failed');}
  ensure(workbook?.worksheets===1 && workbook.dataRows===1,'workbook verification incomplete');
  evidence.reporting={completed:true,definitionId:definition.id,taskId:exported.id,versionNumber:1,rowCount:1,downloadBytes:bytes.length,downloadVerified:true};

  await send('tenant-printing-denied',printRoot+'/preview','POST',{versionNumber:1},403);
  await send('anonymous-printing-denied',printRoot+'/preview','POST',{versionNumber:1},401,null);
  evidence.printing.tenantPreviewDenied=true;
  const printCatalog='/api/v1/printing/published-templates';
  const printPreview=printCatalog+'/'+template.id+'/preview';
  const grantedPrint=await send('printing-catalog',printCatalog);
  const printVisible=grantedPrint.filter(item=>item.templateId===template.id);
  ensure(printVisible.length===1 && printVisible[0].versionNumber===1,'printing catalog version mismatch');
  ensure(!/"(?:layoutHtml|boundFields)"/iu.test(JSON.stringify(grantedPrint)),'printing catalog leaked rendering data');
  const rendered=await send('printing-tenant-preview',printPreview,'POST',{versionNumber:null});
  ensure(rendered.templateId===template.id && rendered.versionNumber===1,'printing version mismatch');
  ensure(rendered.formSchemaKey==='printing.tenant_profile_card' && rendered.boundFields?.tenantName===switched.context.name
   && rendered.boundFields?.tenantCode===switched.context.identifier,'printing binding tenant mismatch');
  const encode=value=>value.replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;').replaceAll("'",'&#39;');
  ensure(typeof rendered.html==='string' && rendered.html==='<article>'+encode(switched.context.name)+' / '+encode(switched.context.identifier)+'</article>',
   'printing rendered HTML mismatch');
  await send('printing-ungranted-version-denied',printPreview,'POST',{versionNumber:2},403);
  await send('printing-anonymous-published-denied',printPreview,'POST',{versionNumber:1},401,null);
  if (businessTemplate) {
   const businessPreview=printCatalog+'/'+businessTemplate.id+'/preview';
   const metadata=grantedPrint.find(item=>item.templateId===businessTemplate.id);
   ensure(metadata?.requiresRecordId===true,'business record requirement metadata missing');
   await send('business-printing-record-required',businessPreview,'POST',{versionNumber:1},400);
   await send('business-printing-record-missing',businessPreview,'POST',{versionNumber:1,recordId:randomUUID()},404);
   const businessRendered=await send('business-printing-preview',businessPreview,'POST',{versionNumber:1,recordId:businessRecordId,tenantId:randomUUID()});
   ensure(businessRendered.templateId===businessTemplate.id && businessRendered.versionNumber===1 && businessRendered.formSchemaKey==='enterprise_request.request_summary',
    'business printing identity mismatch');
   ensure(businessRendered.boundFields?.title==='Enterprise Worker request' && businessRendered.boundFields.totalAmount==='123.45'
    && businessRendered.boundFields.status==='Draft' && businessRendered.html.includes('Enterprise Worker request'), 'business printing binding mismatch');
   ensure(await send('business-printing-revoke',businessPrintGrant,'DELETE',undefined,200,revoker)===true,'business printing revoke failed');
   await send('business-printing-revoked-denied',businessPreview,'POST',{versionNumber:1,recordId:businessRecordId},403);
   evidence.printing.businessRecordVerified=true;
  }
  evidence.printing.completed=true; evidence.printing.status='tenant-published-preview-verified';
  evidence.printing.currentTenantBindingVerified=true;
  ensure(await send('printing-revoke',printGrant,'DELETE',undefined,200,revoker)===true,'printing version revoke failed');
  await send('printing-revoked-preview-denied',printPreview,'POST',{versionNumber:1},403);
  const revokedPrinting=await send('printing-revoked-catalog',printCatalog);
  ensure(!revokedPrinting.some(item=>item.templateId===template.id),'revoked printing version remains in catalog');
  evidence.printing.revokedAccessDenied=true;

  ensure(await send('revoke',grant,'DELETE',undefined,200,revoker)===true,'version revoke failed');
  await send('revoked-download-denied',download,'GET',undefined,403);
  await send('revoked-execute-denied',root+'/execute','POST',{versionNumber:1,parameters:[]},404);
  await send('revoked-export-denied','/api/v1/reporting/export-tasks','POST',{definitionId:definition.id,formatKey:'excel',versionNumber:1,parameters:[]},404);
  const revokedCatalog=await send('revoked-catalog',reportCatalog);
  ensure(Array.isArray(revokedCatalog.items) && revokedCatalog.total===revokedCatalog.items.length,'revoked catalog page incomplete');
  ensure(!revokedCatalog.items.some(item=>item.id===definition.id),'revoked definition remains in catalog');
  evidence.reporting.revokedAccessDenied=true;
  evidence.reporting.revokerDifferentUser=true;
  if (verifyPrintingBrowser) {
   // 浏览器登录会轮换同一 admin 会话，放在所有 HTTP 断言之后；撤权由独立 Host 用户执行。
   ensure(await send('browser-profile-regrant',printGrant,'PUT',undefined,200,revoker)===true,'browser profile regrant failed');
   if (businessPrintGrant) ensure(await send('browser-business-regrant',businessPrintGrant,'PUT',undefined,200,revoker)===true,'browser business regrant failed');
   ensure(await send('browser-report-first-regrant',grant,'PUT',undefined,200,revoker)===true,'browser first report regrant failed');
   ensure(await send('browser-report-second-grant',root+'/versions/2/tenant-grants/'+tenantId,'PUT',undefined,200,revoker)===true,'browser second report grant failed');
   stage='printing-browser';
   evidence.printing.browser=await verifyPrintingBrowser({templateId:template.id,businessTemplateId:businessTemplate?.id,
    tenantName:switched.context.name,tenantId,recordId:businessRecordId,
    reportingDefinitionId:definition.id,reportingDefinitionKey:definition.definitionKey,reportingExpectedValue:engine,
    revokeReporting:async()=>{
     ensure(await send('browser-report-first-revoke',grant,'DELETE',undefined,200,revoker)===true,'browser first report revoke failed');
     ensure(await send('browser-report-second-revoke',root+'/versions/2/tenant-grants/'+tenantId,'DELETE',undefined,200,revoker)===true,'browser second report revoke failed');
    },
    revoke:async()=>{
     ensure(await send('browser-profile-revoke',printGrant,'DELETE',undefined,200,revoker)===true,'browser profile revoke failed');
     if(businessPrintGrant) ensure(await send('browser-business-revoke',businessPrintGrant,'DELETE',undefined,200,revoker)===true,'browser business revoke failed');
    }});
   ensure(evidence.printing.browser?.completed===true,'printing browser verification incomplete');
  }
  evidence.completed=true;return evidence;
 } catch(error) {
  // 网络、JSON 和验证器异常可能带任意响应值；只传播本工具拥有的固定诊断。
  evidence.error=error instanceof AcceptanceError || error instanceof PrintingBrowserAcceptanceError
   ? error.message : stage+': acceptance failed';
  throw new Error(evidence.error);
 } finally {writeFileSync(logPath,JSON.stringify(evidence,null,2));}
}
