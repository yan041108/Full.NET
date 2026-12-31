import assert from 'node:assert/strict';
import test from 'node:test';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { verifyEnterpriseDataOutputHttp } from './support/application-enterprise-data-output.mjs';

const tenantId = '01980000-0000-7000-8000-000000000001';
const definitionId = '01980000-0000-7000-8000-000000000002';
const taskId = '01980000-0000-7000-8000-000000000003';
const templateId = '01980000-0000-7000-8000-000000000004';

function fixture({wrongVersion=false, emptyQuery=false, corruptWorkbook=false, printingAllowed=false, revokedAllowed=false, leakedCatalog=false, failedHttp=false, invalidId=false, wrongTaskDefinition=false, revokedSession=false, wrongPrintingVersion=false, wrongPrintingTenant=false, revokedPrintingAllowed=false,businessPrinting=false,wrongBusinessBinding=false,missingBusinessRecordAllowed=false,browserSecondReportGrantRejected=false,exportPendingReads=0} = {}) {
 const root = mkdtempSync(join(tmpdir(),'enterprise-output-http-'));
 const logPath = join(root,'result.json');
 const businessTemplateId='01980000-0000-7000-8000-000000000009';const businessRecordId='01980000-0000-7000-8000-000000000010';
 let businessGranted=false;let printGranted = false; let granted = false; let published = 0; let activeToken = 'Bearer HOST_SECRET'; let checkedWorkbook = false;
 const requests = [];
 let revokerCredentials;
 const roleId='01980000-0000-7000-8000-000000000007';
 const userId='01980000-0000-7000-8000-000000000008';
 const source = {providerKey:'sql_server',serverHost:'127.0.0.1',port:1433,databaseName:'master',username:'sa',password:'DATABASE_SECRET',trustServerCertificate:true};
 const request = async (url, options) => {
  const path = new URL(url).pathname; const method = options.method;
  const input = options.body ? JSON.parse(options.body) : undefined;
  requests.push({path,method,input});
  const token = options.headers.Authorization;
  if (!token) return Response.json({code:'authentication.required'}, {status:401});
  assert.equal(token, (path.includes('tenant-grants') && (method==='DELETE'||token==='Bearer REVOKER_SECRET')) || path.endsWith('/me/password') ? 'Bearer REVOKER_SECRET' : activeToken);
  if (revokedSession && !granted && path.endsWith('/download')) return Response.json({code:'authentication.required'}, {status:401});
  if (path==='/api/v1/identity/roles' && method==='POST') { assert.match(input.code,/^[a-z][a-z0-9-]{2,63}$/u); return Response.json({id:roleId,version:1},{status:201}); }
  if (path===`/api/v1/identity/roles/${roleId}/permissions`) {
   assert.deepEqual(input.permissionCodes,['reporting.definitions.grant_tenants','printing.templates.read','printing.templates.grant_tenants']); assert.equal(input.version,1);
   return Response.json({id:roleId,version:2,permissionCodes:input.permissionCodes});
  }
  if (path==='/api/v1/identity/users' && method==='POST') { revokerCredentials={username:input.username,password:input.password}; return Response.json({id:userId,version:1},{status:201}); }
  if (path===`/api/v1/identity/users/${userId}/roles`) {
   if(method==='PUT') assert.deepEqual(input,{roleIds:[roleId],version:1});
   return Response.json({userId,roleIds:method==='PUT'?[roleId]:[],version:1});
  }
  if (path==='/api/v1/me/password') { assert.equal(options.headers.Cookie,'fullnet-csrf=REVOKER_CSRF_SECRET'); assert.equal(options.headers['X-CSRF-Token'],'REVOKER_CSRF_SECRET'); assert.equal(input.currentPassword,revokerCredentials.password); assert.notEqual(input.newPassword,input.currentPassword); return Response.json({accessToken:'REVOKER_SECRET'}); }
  if (path.endsWith('/groups')) return Response.json({id:'01980000-0000-7000-8000-000000000005'}, {status:201});
  if (path.endsWith('/data-sources')) { assert.equal(input.password,source.password); return Response.json({id:'01980000-0000-7000-8000-000000000006'}, {status:201}); }
  if (path.endsWith('/definitions') && method==='POST') return Response.json({id:definitionId,version:1}, {status:201});
  if (path===`/api/v1/reporting/definitions/${definitionId}`) return Response.json({id:definitionId,version:2});
  if (path.endsWith('/publish') && path.includes('/reporting/')) return Response.json({definitionId,versionNumber:++published});
  if (path.includes('/printing/') && path.includes('tenant-grants')) { if(path.includes(businessTemplateId)) businessGranted=method==='PUT';else printGranted=method==='PUT'; return Response.json(true); }
  if (path.includes('tenant-grants')) { if(browserSecondReportGrantRejected && method==='PUT' && path.includes('/versions/2/')) return Response.json({code:'fixture.rejected'},{status:500}); granted=method==='PUT'; return Response.json(true); }
  if (path.endsWith('/tenancy/context')) {
   assert.equal(input.tenantId,tenantId); activeToken='Bearer TENANT_SECRET';
   return Response.json({accessToken:'TENANT_SECRET',context:{tenantId,identifier:'local',name:'Local tenant'}});
  }
  if (path.endsWith('/tenancy/available')) return Response.json([{id:tenantId,identifier:'local',name:'Local tenant'}]);
  if (path.endsWith('/published-definitions')) {
   const query=new URL(url).searchParams;
   assert.equal(query.get('nameContains'),'Output acceptance');
   assert.equal(query.get('pageSize'),'100');
   const items=granted ? [{id:definitionId,versionNumber:1,
    ...(leakedCatalog ? {serverHost:source.serverHost,passwordProtected:'secret'} : {})}] : [];
   return Response.json({items,page:1,pageSize:100,total:items.length});
  }
  if (path.endsWith('/definitions') && method==='GET') return Response.json({code:'authorization.permission_denied'}, {status:403});
  if (path.endsWith('/execute')) {
   if (input.versionNumber===2 || (!granted && !revokedAllowed)) return Response.json({code:'reporting.published.not_found'}, {status:404});
   if (failedHttp) return Response.json({detail:'DATABASE_SECRET TENANT_SECRET unknown-password'}, {status:500});
   return Response.json({definitionId,versionNumber:wrongVersion?2:1,columns:[{columnKey:'EngineVersion'}],
    rows:emptyQuery?[]:[{values:{EngineVersion:'16.0.4135.4'}}]});
  }
  if (path.endsWith('/export-tasks') && method==='POST') {
   if (!granted && !revokedAllowed) return Response.json({code:'reporting.published.not_found'}, {status:404});
   return Response.json({id:invalidId?'DATABASE_SECRET':taskId,definitionId,versionNumber:1,statusKey:'queued',rowCount:0}, {status:201});
  }
  if(path===`/api/v1/reporting/export-tasks/${taskId}` && method==='GET') {
   const pending=exportPendingReads>0;
   if (pending) exportPendingReads--;
   return Response.json({id:taskId,definitionId:wrongTaskDefinition?templateId:definitionId,versionNumber:1,
    statusKey:pending?'processing':'succeeded',rowCount:pending?0:1});
  }
  if (path.endsWith('/download')) {
   if (!granted && !revokedAllowed) return Response.json({code:'authorization.permission_denied'}, {status:403});
   return new Response(new Uint8Array(corruptWorkbook?[80,75,0]:[80,75,1]), {headers:{'Content-Type':'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'}});
  }
  if (path.endsWith('/printing/templates') && method==='POST') return Response.json({id:input.formSchemaKey==='enterprise_request.request_summary'?businessTemplateId:templateId,version:1}, {status:201});
  if (path.endsWith('/publish') && path.includes('/printing/')) return Response.json({templateId,versionNumber:1,layoutHtml:'<article>{{tenantName}} / {{tenantCode}}</article>'});
  if (path.endsWith('/published-templates')) return Response.json([...(printGranted?[{templateId,versionNumber:1}]:[]),...(businessGranted?[{templateId:businessTemplateId,versionNumber:1,requiresRecordId:true}]:[])]);
  if (path.includes('/published-templates/') && path.endsWith('/preview')) {
   if(path.includes(businessTemplateId)) {
    if(!businessGranted) return Response.json({code:'authorization.permission_denied'},{status:403});
    if(!input.recordId&&!missingBusinessRecordAllowed) return Response.json({code:'printing.binding_failed'},{status:400});
    if(input.recordId&&input.recordId!==businessRecordId) return Response.json({code:'enterprise_request.enterprise_requests.not_found'},{status:404});
    return Response.json({templateId:businessTemplateId,versionNumber:1,formSchemaKey:'enterprise_request.request_summary',
     boundFields:{title:wrongBusinessBinding?'foreign request':'Enterprise Worker request',totalAmount:'123.45',status:'Draft'},html:'<article>Enterprise Worker request</article>'});
   }
   if(input.versionNumber===2 || (!printGranted && !revokedPrintingAllowed)) return Response.json({code:'authorization.permission_denied'},{status:403});
   return Response.json({templateId,versionNumber:wrongPrintingVersion?2:1,formSchemaKey:'printing.tenant_profile_card',
    boundFields:{tenantName:'Local tenant',tenantCode:wrongPrintingTenant?'other':'local'},html:'<article>Local tenant / local</article>'});
  }
  if (path.endsWith('/preview')) return Response.json({code:'authorization.permission_denied'}, {status:printingAllowed?200:403});
  throw new Error('Unexpected output request: '+method+' '+path);
 };
 return {
  run: (overrides={}) => verifyEnterpriseDataOutputHttp('http://localhost',{hostAccessToken:'HOST_SECRET',tenantId,externalDataSource:source,logPath,request,businessRecordId:businessPrinting?businessRecordId:undefined,...overrides,
   loginHost:async(credentials)=> { assert.deepEqual(credentials,revokerCredentials,'revoker must log in as a distinct owned account'); assert.ok(credentials?.username && credentials.username!=='admin'); return {accessToken:'REVOKER_SECRET',csrfToken:'REVOKER_CSRF_SECRET'}; },verifyWorkbook:async(bytes, expected)=>{
    assert.equal(expected,'16.0.4135.4'); assert.deepEqual([...bytes],[80,75,1],'invalid workbook'); checkedWorkbook=true;
    return {worksheets:1,dataRows:1};
   }}),
  report:()=>JSON.parse(readFileSync(logPath,'utf8')),
  checked:()=>checkedWorkbook,
  requests,
  cleanup:()=>rmSync(root,{recursive:true,force:true}),
 };
}

test('独立应用联合验证精确版本查询、工作簿校验、撤销后拒绝及既有打印权限边界',async()=>{
 const f=fixture();
 try {
  const r=await f.run();assert.equal(r.completed,true);assert.equal(f.checked(),true);
  assert.equal(r.reporting.versionNumber,1);assert.equal(r.reporting.downloadVerified,true);assert.equal(r.reporting.revokedAccessDenied,true);
  assert.equal(r.printing.hostPublished,true);assert.equal(r.printing.tenantPreviewDenied,true);assert.equal(r.printing.status,'tenant-published-preview-verified');assert.equal(r.printing.completed,true);assert.equal(r.printing.revokedAccessDenied,true);
  assert.doesNotMatch(JSON.stringify(f.report()),/HOST_SECRET|TENANT_SECRET|REVOKER_SECRET|REVOKER_CSRF_SECRET|DATABASE_SECRET|16\.0\.4135\.4/u);
  assert.equal(f.requests.filter(r=>r.path.endsWith('/download')).length,2);
 } finally { f.cleanup(); }
});

test('等待同一导出任务完成后才下载工作簿',async()=>{
 const f=fixture({exportPendingReads:1});
 try {
  const result=await f.run();
  assert.equal(result.reporting.downloadVerified,true);
  const completed=f.requests.filter(item=>item.path.startsWith('/api/v1/reporting/export-tasks/'));
  const taskPath='/api/v1/reporting/export-tasks/'+taskId;
  assert.deepEqual(completed.slice(0,3).map(item=>item.path),[taskPath,taskPath,taskPath+'/download']);
 } finally { f.cleanup(); }
});

for (const [name,options,pattern] of [
 ['拒绝打印串用未获授版本',{wrongPrintingVersion:true},/printing version/iu],
 ['拒绝打印绑定其他租户',{wrongPrintingTenant:true},/printing binding/iu],
 ['拒绝打印撤权后仍可预览',{revokedPrintingAllowed:true},/HTTP 200/u],
 ['拒绝报表执行串用未获授版本',{wrongVersion:true},/version/iu],
 ['拒绝空查询冒充实际外部查询',{emptyQuery:true},/row/iu],
 ['拒绝仅有 ZIP 前缀的损坏工作簿',{corruptWorkbook:true},/workbook/iu],
 ['租户打印预览不得被错误放行',{printingAllowed:true},/HTTP 200/u],
 ['会话失效的 401 不得冒充撤权 403',{revokedSession:true},/HTTP 401/u],
 ['拒绝撤销后仍可访问旧结果',{revokedAllowed:true},/HTTP 200/u],
 ['拒绝发布目录泄露连接配置',{leakedCatalog:true},/catalog/iu],
 ['失败证据不保存响应中的未知密码',{failedHttp:true},/HTTP 500/u],
 ['错误对象 ID 不得带入报告',{invalidId:true},/identifier/iu],
 ['当前租户的任务读回不得串用其他报表',{wrongTaskDefinition:true},/task identity/iu],
]) test(name,async()=>{
 const f=fixture(options);
 try {
  await assert.rejects(f.run(),pattern);assert.equal(f.report().completed,false);
  assert.doesNotMatch(JSON.stringify(f.report()),/HOST_SECRET|TENANT_SECRET|REVOKER_SECRET|REVOKER_CSRF_SECRET|DATABASE_SECRET|unknown-password/u);
 } finally { f.cleanup(); }
});


test('业务打印校验真实记录字段及撤权，错误记录不可冒充成功',async()=>{
 const f=fixture({businessPrinting:true});
 try {const r=await f.run();assert.equal(r.printing.businessRecordVerified,true);assert.equal(r.completed,true);}
 finally {f.cleanup();}
});
for(const options of [{wrongBusinessBinding:true},{missingBusinessRecordAllowed:true}]) {
 test('拒绝不正确的业务打印绑定 '+JSON.stringify(options),async()=>{
  const f=fixture({businessPrinting:true,...options});
  try {await assert.rejects(f.run(),/business printing binding|unexpected HTTP 200/u);assert.equal(f.report().completed,false);}
  finally {f.cleanup();}
 });
}
test('浏览器验收必须完成并实际执行撤权回调',async()=>{
 const f=fixture();
 try {
  const r=await f.run({verifyPrintingBrowser:async fixture=>{await fixture.revoke();return {completed:true};}});
  assert.equal(r.printing.browser.completed,true);assert.equal(f.requests.filter(item=>item.path.includes('/printing/')&&item.method==='DELETE').length,2);
 } finally {f.cleanup();}
});
test('未完成的浏览器回调不能升级独立应用验收',async()=>{
 const f=fixture();
 try {await assert.rejects(f.run({verifyPrintingBrowser:async()=>({completed:false})}),/browser verification incomplete/u);assert.equal(f.report().completed,false);}
 finally {f.cleanup();}
});

test('浏览器取得两个报表版本和独立撤权入口，撤权同时回收两个版本',async()=>{
 const f=fixture({businessPrinting:true});
 try {
  const r=await f.run({verifyPrintingBrowser:async browser=>{
   assert.equal(browser.reportingDefinitionId,definitionId);assert.match(browser.reportingExpectedValue,/^\d+\.\d+\.\d+/u);
   await browser.revokeReporting();await browser.revoke();return {completed:true};
  }});
  assert.equal(r.completed,true);
  for(const [version,count] of [[1,2],[2,1]]) assert.equal(f.requests.filter(item=>item.path.includes('/reporting/')&&item.path.includes('/versions/'+version+'/tenant-grants/')&&item.method==='DELETE').length,count);
 } finally {f.cleanup();}
});
test('报表第二版授权失败不能开始浏览器或计通过',async()=>{
 const f=fixture({browserSecondReportGrantRejected:true});let called=false;
 try {await assert.rejects(f.run({verifyPrintingBrowser:async()=>{called=true;return {completed:true};}}),/browser-report-second-grant/u);assert.equal(called,false);assert.equal(f.report().completed,false);}
 finally {f.cleanup();}
});
