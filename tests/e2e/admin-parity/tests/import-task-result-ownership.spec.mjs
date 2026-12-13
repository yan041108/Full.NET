import { expect, test } from '@playwright/test';
import { mockAuthenticatedRefresh } from '../support/authenticated-session.mjs';
import AxeBuilder from '@axe-core/playwright';
import path from 'node:path';
const id='019bc2b1-2a40-7cc3-8992-a80de51bf299';
const otherId='019bc2b1-2a40-7cc3-8992-a80de51bf298';
const task={id,tenantId:id,schemaKey:'organization.tenant_positions',schemaDisplayName:'导入归属样例',worksheetKey:'positions',
 sourceRetention: { stateKey: 'available', expiresAtUtc: '2027-01-01T00:00:00Z', releasedAtUtc: null }, sourceFileId:id,sourceFileName:'positions.xlsx',statusKey:'preview_succeeded',totalRows:1,validRowCount:1,invalidRowCount:0,errorCode:null,
 requestedByUserId:id,createdAtUtc:'2026-10-10T00:00:00Z',previewCompletedAtUtc:null,processedRowCount:0,succeededRowCount:0,
 executionFailedRowCount:0,nextLineNumber:0,executionStartedAtUtc:null,executionCompletedAtUtc:null,hasErrorReceipt:false,version:1,previewRows:[]};
const json=(route,value)=>route.fulfill({status:200,contentType:'application/json',body:JSON.stringify(value)});
async function boot(page,withTask=false){
 await page.addInitScript(()=>localStorage.setItem('fullnet.admin.locale','zh-CN'));
 await page.route('**/api/v1/**',route=>route.fulfill({status:404}));
 await mockAuthenticatedRefresh(page, route=>json(route,{accessToken:'fixture',tokenType:'Bearer',expiresAtUtc:'2099-01-01T00:00:00Z'}));
 await page.route('**/api/v1/me',route=>json(route,{id,username:'fixture',displayName:'Tenant',tenantId:id,
  actorScope:`tenant:${id.replaceAll('-','')}`,scope:`tenant:${id.replaceAll('-','')}`,isSuperAdministrator:false,passwordChangeRequired:false,
  permissions:['import_export.import_tasks.read','import_export.import_tasks.create','import_export.static_schemas.read',
   'import_export.import_tasks.execute','organization.positions.import'],sessionId:id,preferredLocale:'zh-CN',profileVersion:1}));
 await page.route('**/api/v1/navigation',route=>json(route,[{id:'fixture',parentId:null,routeName:'import-export-tasks',path:'/import-export/tasks',
  componentKey:'import-export-tasks',title:'导入任务',caption:'',icon:'document',order:1,requiredPermission:'import_export.import_tasks.read',children:[]}]));
 const counters={lists:0,schemas:0};
 await page.route('**/api/v1/import-export/tasks?*',route=>{counters.lists++;return json(route,{items:withTask?[task]:[],page:1,pageSize:20,total:withTask?1:0});});
 await page.route('**/api/v1/import-export/schemas',route=>{counters.schemas++;return json(route,[{schemaKey:task.schemaKey,displayName:'租户职位',
  scopeKey:'tenant',requiredPermission:'organization.positions.import',worksheets:[{worksheetKey:'positions',displayName:'职位',headerColumns:['Code','Name']}]}]);});
 await page.goto('/#/import-export/tasks');await expect(page.getByTestId('import-export-task-create')).toBeEnabled();await expect.poll(()=>counters.lists).toBe(1);
 return counters;
}
async function openAndUpload(page){
 await page.getByTestId('import-export-task-create').click();await expect(page.getByTestId('import-create-schema')).toContainText('租户职位');
 // 受控字节仅验证客户端归属与 multipart，不作为服务端工作簿解析证据。
 await page.getByTestId('import-create-file').setInputFiles({name:'positions.xlsx',mimeType:'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',buffer:Buffer.from('controlled-upload')});
}

test('来源失效阻止反复恢复，核对已成功行后可重新上传创建任务', async ({page}, info) => {
 await page.setViewportSize({width:Number(process.env.FULLNET_ADMIN_PARITY_VIEWPORT_WIDTH ?? 1440),height:1000});
 await boot(page,true);const partial={...task,statusKey:'execution_partial',succeededRowCount:1,processedRowCount:2,executionFailedRowCount:1,hasErrorReceipt:false};
 let resumes=0,uploads=0;
 await page.route(`**/api/v1/import-export/tasks/${id}`,route=>json(route,partial));
 await page.route(`**/api/v1/import-export/tasks/${id}/resume`,route=>{resumes++;return route.fulfill({status:409,contentType:'application/problem+json',body:JSON.stringify({type:'about:blank',status:409,code:'import_export.source.unavailable',title:'Source unavailable'})});});
 await page.route('**/api/v1/import-export/tasks',route=>{uploads++;return json(route,{...task,id:otherId,sourceFileId:otherId});});
 await page.getByTestId('import-export-task-detail').click();await page.getByTestId('import-export-task-resume').click();
 await expect(page.getByTestId('import-source-unavailable')).toContainText('已经成功的行不会撤销');
 await expect(page.getByTestId('import-export-task-resume')).toBeDisabled();await expect(page.getByTestId('import-export-task-retry')).toBeDisabled();expect(resumes).toBe(1);
 const drawerBox=await page.getByRole('dialog',{name:'任务详情',exact:true}).boundingBox();expect(drawerBox.x).toBeGreaterThanOrEqual(0);expect(drawerBox.x+drawerBox.width).toBeLessThanOrEqual(page.viewportSize().width);
 await expect(page.getByRole('dialog',{name:'任务详情',exact:true})).not.toContainText('{succeeded}');
 expect((await new AxeBuilder({page}).include('[role="dialog"]').withTags(['wcag2a','wcag2aa','wcag21a','wcag21aa']).analyze()).violations).toEqual([]);
 await page.screenshot({path:path.resolve(info.outputDir,'..','import-source-unavailable.png'),fullPage:true,animations:'disabled'});
 await page.getByTestId('import-source-replace').click();await expect(page.getByTestId('import-create-schema')).toContainText('租户职位');
 await expect(page.getByTestId('import-create-file')).toHaveValue('');expect(uploads).toBe(0);
 await page.getByTestId('import-create-file').setInputFiles({name:'corrected.xlsx',mimeType:'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',buffer:Buffer.from('controlled-new-source')});
 await page.getByTestId('import-create-submit').click();await expect(page.getByTestId('import-export-task-execute')).toBeEnabled();expect(uploads).toBe(1);expect(resumes).toBe(1);
});

for(const field of ['schemaKey','worksheetKey']){
 test(`创建拒绝错配${field}且可重试，不误开详情`,async({page})=>{
  const counters=await boot(page);let uploads=0;
  await page.route('**/api/v1/import-export/tasks',route=>{
   expect(route.request().method()).toBe('POST');expect(route.request().headers()['content-type']).toMatch(/^multipart\/form-data; boundary=/u);
   const body=route.request().postData();expect(body).toContain(task.schemaKey);expect(body).toContain('name="worksheetKey"');
   uploads++;return json(route,uploads===1?{...task,[field]:'another'}:task);
  });
  await openAndUpload(page);await page.getByTestId('import-create-submit').click();
   await expect(page.locator('.el-message--error')).toBeVisible();await expect(page.getByTestId('import-create-submit')).toHaveCount(0);
   await expect(page.getByTestId('import-create-receipt')).toBeVisible(); expect(uploads).toBe(1);
  await expect(page.getByTestId('import-export-task-execute')).toHaveCount(0);await expect(page.locator('.el-message--success')).toHaveCount(0);
   expect(counters.lists).toBe(1);
   await page.getByTestId('import-create-recovery').click(); await page.getByTestId('import-create-recovery-confirm').click(); expect(uploads).toBe(1);
   await page.getByTestId('import-create-submit').click();
  await expect(page.getByTestId('import-export-task-execute')).toBeVisible();expect(uploads).toBe(2);await expect.poll(()=>counters.lists).toBe(2);
 });
}

test('详情拒绝其他任务ID，原任务重新读取后仍可操作',async({page})=>{
 await boot(page,true);let reads=0;
 await page.route(`**/api/v1/import-export/tasks/${id}`,route=>{reads++;return json(route,reads===1?{...task,id:otherId,schemaDisplayName:'不应显示的新任务'}:task);});
 await page.getByTestId('import-export-task-detail').click();await expect(page.getByTestId('import-task-detail-problem')).toBeVisible();
 await expect(page.getByRole('dialog')).toBeVisible();await expect(page.getByText('不应显示的新任务')).toHaveCount(0);
 await expect(page.getByTestId('import-export-task-execute')).toHaveCount(0);
 await page.getByTestId('import-export-task-detail-refresh').click();await expect(page.getByTestId('import-export-task-execute')).toBeVisible();expect(reads).toBe(2);
});

test('执行拒绝其他任务ID，不刷新或显示成功，重试接入原任务',async({page})=>{
 const counters=await boot(page,true);let executes=0;
 await page.route(`**/api/v1/import-export/tasks/${id}`,route=>json(route,task));
 await page.route(`**/api/v1/import-export/tasks/${id}/execute`,route=>{
  executes++;return json(route,executes===1?{...task,id:otherId,schemaDisplayName:'不应显示的新任务'}:{...task,statusKey:'execution_succeeded',version:2});
 });
 await page.getByTestId('import-export-task-detail').click();await page.getByTestId('import-export-task-execute').click();
 await expect(page.locator('.el-message--error')).toBeVisible();await expect(page.getByTestId('import-export-task-execute')).toBeDisabled();
 await expect(page.getByText('不应显示的新任务')).toHaveCount(0);await expect(page.locator('.el-message--success')).toHaveCount(0);expect(counters.lists).toBe(1);
 await page.getByTestId('import-export-task-detail-refresh').click(); await expect(page.getByTestId('import-export-task-execute')).toBeEnabled(); expect(executes).toBe(1);
 await page.getByTestId('import-export-task-execute').click();await expect(page.locator('.el-message--success')).toBeVisible();
 await expect(page.getByTestId('import-export-task-execute')).toHaveCount(0);expect(executes).toBe(2);await expect.poll(()=>counters.lists).toBe(2);
});

test('关闭在途上传不打开旧详情或刷新，重开清空文件并重读目录',async({page})=>{
 const counters=await boot(page);let uploads=0;let release;let finished=false;
 const pending=new Promise(resolve=>{release=resolve;});
 await page.route('**/api/v1/import-export/tasks',async route=>{uploads++;await pending;await json(route,task).catch(()=>{});finished=true;});
 await openAndUpload(page);await page.getByTestId('import-create-submit').click();await expect.poll(()=>uploads).toBe(1);
 await page.getByRole('dialog').getByRole('button',{name:'取消',exact:true}).click();await expect(page.getByRole('dialog')).toHaveCount(0);
 release();await expect.poll(()=>finished).toBe(true);expect(counters.lists).toBe(1);
 await expect(page.locator('.el-message--success')).toHaveCount(0);await expect(page.getByTestId('import-export-task-execute')).toHaveCount(0);
 await page.getByTestId('import-export-task-create').click();await expect(page.getByTestId('import-create-schema')).toContainText('租户职位');
 await expect(page.getByTestId('import-create-file')).toHaveValue('');await expect.poll(()=>counters.schemas).toBe(2);
});
