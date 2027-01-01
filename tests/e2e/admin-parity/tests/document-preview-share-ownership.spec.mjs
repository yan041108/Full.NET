import { expect, test } from '@playwright/test';
import { waitForDialogAppearance } from '../support/dialog-appearance.mjs';
import { mockAuthenticatedRefresh } from '../support/authenticated-session.mjs';
import AxeBuilder from '@axe-core/playwright';
import path from 'node:path';
const id='019bc2b1-2a40-7cc3-8992-a80de51bf299',other='019bc2b1-2a40-7cc3-8992-a80de51bf298';
const task={id,documentItemId:id,documentTitle:'预览归属样例',versionId:null,sourceFileId:id,outputFileId:id,statusKey:'succeeded',providerKey:'fixture',errorCode:null,requestedByUserId:id,createdAtUtc:'2026-10-10T00:00:00Z',startedAtUtc:null,completedAtUtc:null,version:1};
const publicTask={...task,versionId:other,requestedByUserId:null,previewGrant:'fixture-grant',previewPollUntilUtc:'2099-01-01T00:00:00Z'};
const access=(code,title,mimeType='text/plain')=>({shareId:id,documentId:id,shareCode:code,title,fileName:'spec.docx',mimeType,fileSizeBytes:12,hasPassword:false,accessCountRemaining:9,previewGrant:'fixture-grant'});
const json=(route,value)=>route.fulfill({status:200,contentType:'application/json',body:JSON.stringify(value)});
const office='application/vnd.openxmlformats-officedocument.wordprocessingml.document';
async function publicBoot(page){await page.addInitScript(()=>localStorage.setItem('fullnet.admin.locale','zh-CN'));await page.route('**/api/v1/**',route=>route.fulfill({status:404}));}
async function officeBoot(page){
 await publicBoot(page);
 await page.route('**/api/v1/document/public/preview-capabilities',route=>json(route,{enabled:true,allowedMimeTypes:[office],maxInputBytes:52428800,maxAttempts:3,providerKey:'fixture'}));
 await page.route('**/api/v1/document/public/shares/OLD/access',route=>{
  expect(route.request().postDataJSON().requestKey).toMatch(/^[0-9a-f-]{36}$/);
  return json(route,access('OLD','当前分享',office));
 });
}

test('公开分享切换码后重读新分享，旧访问迟到不能覆盖',async({page})=>{
 await publicBoot(page);let release,started=false,finished=false,oldCancelled=false;page.on('requestfailed',request=>{if(request.url().endsWith('/OLD/access'))oldCancelled=true;});const pending=new Promise(resolve=>{release=resolve;});
 await page.route('**/api/v1/document/public/shares/OLD/access',async route=>{started=true;await pending;await json(route,access('OLD','旧分享敏感文档')).catch(()=>{});finished=true;});
 await page.route('**/api/v1/document/public/shares/NEW/access',route=>json(route,access('NEW','新分享文档')));
 await page.route('**/api/v1/document/public/shares/NEW/content',route=>route.fulfill({status:200,contentType:'text/plain',body:'new'}));
 await page.goto('/#/document/share/OLD');await expect.poll(()=>started).toBe(true);
 await page.goto('/#/document/share/NEW');await expect(page.getByText('新分享文档',{exact:true})).toBeVisible();release();await expect.poll(()=>finished).toBe(true);await expect.poll(()=>oldCancelled).toBe(true);
 await expect(page.getByText('旧分享敏感文档')).toHaveCount(0);await expect(page.getByTestId('document-public-share-text')).toHaveText('new');
});
for(const change of [{documentItemId:other},{versionId:null}]){
 test('公开分享拒绝错配预览创建 '+Object.keys(change)[0],async({page})=>{
  await officeBoot(page);let polls=0,contents=0;
  await page.route('**/api/v1/document/public/shares/OLD/preview-task',route=>json(route,{...publicTask,...change}));
  await page.route('**/api/v1/document/public/shares/OLD/preview-tasks/*',route=>{polls++;return json(route,task);});
  await page.route('**/api/v1/document/public/shares/OLD/preview-tasks/*/content',route=>{contents++;return route.fulfill({status:200,contentType:'application/pdf',body:'controlled'});});
  await page.goto('/#/document/share/OLD');await expect(page.locator('.el-alert')).toBeVisible();expect(polls).toBe(0);expect(contents).toBe(0);await expect(page.locator('iframe')).toHaveCount(0);
 });
}
test('公开分享轮询拒绝其他任务ID，不下载输出',async({page})=>{
 await officeBoot(page);let contents=0;
 await page.route('**/api/v1/document/public/shares/OLD/preview-task',route=>json(route,publicTask));
 await page.route('**/api/v1/document/public/shares/OLD/preview-tasks/'+id,route=>json(route,{...publicTask,id:other}));
 await page.route('**/api/v1/document/public/shares/OLD/preview-tasks/*/content',route=>{contents++;return route.fulfill({status:200,contentType:'application/pdf',body:'controlled'});});
 await page.goto('/#/document/share/OLD');await expect(page.locator('.el-alert')).toBeVisible();expect(contents).toBe(0);await expect(page.locator('iframe')).toHaveCount(0);
});
test('公开分享凭据贯穿固定版本的创建、轮询和 PDF 读取',async({page})=>{
 await officeBoot(page);const calls=[];
 for(const [suffix,kind] of [['preview-task','create'],[`preview-tasks/${id}`,'poll'],[`preview-tasks/${id}/content`,'content']]){
  await page.route(`**/api/v1/document/public/shares/OLD/${suffix}`,route=>{
   expect(route.request().postDataJSON()).toEqual({previewGrant:'fixture-grant'});
   expect(route.request().headers().authorization).toBeUndefined();calls.push(kind);
   return kind==='content' ? route.fulfill({status:200,contentType:'application/pdf',body:'%PDF-1.7\nfixture'}) : json(route,publicTask);
  });
 }
 await page.goto('/#/document/share/OLD');
 await expect(page.locator('iframe')).toBeVisible();
 expect(calls).toEqual(['create','poll','content']);
});
async function hostBoot(page,rows=[]){
 await publicBoot(page);let lists=0;
 await mockAuthenticatedRefresh(page, route=>json(route,{accessToken:'fixture',tokenType:'Bearer',expiresAtUtc:'2099-01-01T00:00:00Z'}));
 await page.route('**/api/v1/me',route=>json(route,{id,username:'fixture',displayName:'Host',tenantId:null,actorScope:'host',scope:'host',isSuperAdministrator:false,passwordChangeRequired:false,permissions:['document.host_preview_tasks.read','document.host_preview_tasks.create'],sessionId:id,preferredLocale:'zh-CN',profileVersion:1}));
 await page.route('**/api/v1/navigation',route=>json(route,[{id:'fixture',parentId:null,routeName:'document-preview-tasks',path:'/document/preview-tasks',componentKey:'document-preview-tasks',title:'文档预览任务',caption:'',icon:'document',order:1,requiredPermission:'document.host_preview_tasks.read',children:[]}]));
 await page.route('**/api/v1/document/public/preview-capabilities',route=>json(route,{enabled:true,allowedMimeTypes:[office],maxInputBytes:52428800,maxAttempts:3,providerKey:'fixture'}));
 await page.route('**/api/v1/document/host/preview-tasks?*',route=>{lists++;return json(route,{items:rows,page:1,pageSize:20,total:rows.length});});
 await page.goto('/#/document/preview-tasks');await expect(page.getByTestId('document-preview-task-create')).toBeEnabled();await expect.poll(()=>lists).toBe(1);return()=>lists;
}
async function openCreate(page){await page.getByTestId('document-preview-task-create').click();await page.getByTestId('document-preview-task-editor-form').locator('input').nth(0).fill(id);}
test('后台创建拒绝错配文档，不误报成功或刷新，重试仍可提交',async({page})=>{
 const lists=await hostBoot(page);let creates=0;
 const created = {...task, versionId:other, statusKey:'pending', outputFileId:null};
 await page.route('**/api/v1/document/host/preview-tasks',route=>{creates++;return json(route,creates===1?{...created,documentItemId:other}:created);});
 await page.route('**/api/v1/document/host/preview-tasks/'+id,route=>json(route,created));
 await openCreate(page);await page.getByTestId('document-preview-task-editor-submit').click();await expect(page.locator('.el-alert--error')).toBeVisible();
 await expect(page.getByTestId('document-preview-task-editor-submit')).toHaveCount(0);expect(lists()).toBe(1);await expect(page.locator('.el-message--success')).toHaveCount(0);
 await page.getByTestId('document-preview-recovery').click(); await page.getByTestId('document-preview-recovery-confirm').click(); expect(creates).toBe(1);
 await page.getByTestId('document-preview-task-editor-submit').click();await expect(page.getByTestId('document-preview-task-editor-submit')).toHaveCount(0);
 await expect(page.getByTestId('document-preview-detail')).toContainText(task.documentTitle); await expect(page.getByTestId('document-preview-version-id')).toHaveText(other);
 await expect(page.getByTestId('document-preview-detail-problem')).toHaveCount(0);
 await expect.poll(lists).toBe(2);await expect(page.locator('.el-message--success')).toBeVisible();expect(creates).toBe(2);
});
test('后台关闭在途创建不刷新或反馈，重开不残留文档和版本',async({page})=>{
 const lists=await hostBoot(page);let release,started=false,finished=false;const pending=new Promise(resolve=>{release=resolve;});
 await page.route('**/api/v1/document/host/preview-tasks',async route=>{started=true;await pending;await json(route,{...task,versionId:id}).catch(()=>{});finished=true;});
 await openCreate(page);await page.getByTestId('document-preview-task-editor-form').locator('input').nth(1).fill(id);
 await page.getByTestId('document-preview-task-editor-submit').click();await expect.poll(()=>started).toBe(true);
 await page.getByRole('dialog').getByRole('button',{name:'取消',exact:true}).click();await expect(page.getByRole('dialog')).toHaveCount(0);release();await expect.poll(()=>finished).toBe(true);
 expect(lists()).toBe(1);await expect(page.locator('.el-message--success')).toHaveCount(0);await expect(page.locator('.el-alert--error')).toHaveCount(0);await expect(page.getByTestId('document-preview-unconfirmed')).toBeVisible();await page.getByTestId('document-preview-task-create').click();
 const inputs=page.getByTestId('document-preview-task-editor-form').locator('input');await expect(inputs.nth(0)).toHaveValue('');await expect(inputs.nth(1)).toHaveValue('');
});

test('后台结果丢失后确认重新生成固定版本，保留原任务',async({page},info)=>{
 await page.setViewportSize({width:Number(process.env.FULLNET_ADMIN_PARITY_VIEWPORT_WIDTH??1440),height:1000});
 const original={...task,versionId:id},fresh={...original,id:other,statusKey:'pending',outputFileId:null};const rows=[original];
 await hostBoot(page,rows);let creates=0;
 await page.route(`**/api/v1/document/host/preview-tasks/${id}/content`,route=>route.fulfill({status:404,contentType:'application/problem+json',body:JSON.stringify({status:404,code:'files.file.not_found',title:'Result missing'})}));
 await page.route('**/api/v1/document/host/preview-tasks',route=>{creates++;expect(route.request().postDataJSON()).toEqual({documentItemId:id,versionId:id});rows.push(fresh);return json(route,fresh);});
 await page.route(`**/api/v1/document/host/preview-tasks/${other}`,route=>json(route,fresh));
 await page.getByTestId('document-preview-task-open-pdf').click();await expect(page.getByTestId('document-preview-task-regenerate')).toBeVisible();expect(creates).toBe(0);
 await page.getByTestId('document-preview-task-regenerate').click();const dialog=page.getByRole('dialog');const inputs=page.getByTestId('document-preview-task-editor-form').locator('input');
 await expect(inputs.nth(0)).toHaveValue(id);await expect(inputs.nth(1)).toHaveValue(id);await expect(inputs.nth(0)).toBeDisabled();await expect(inputs.nth(1)).toBeDisabled();
 await expect(page.getByTestId('document-preview-regeneration-hint')).toContainText('原任务及其状态保留');expect(creates).toBe(0);
 await waitForDialogAppearance(dialog);
 const box=await dialog.boundingBox();expect(box.x).toBeGreaterThanOrEqual(0);expect(box.x+box.width).toBeLessThanOrEqual(page.viewportSize().width);
 expect((await new AxeBuilder({page}).include('[role="dialog"]').withTags(['wcag2a','wcag2aa','wcag21a','wcag21aa']).analyze()).violations).toEqual([]);
 await page.screenshot({path:path.resolve(info.outputDir,'..','document-preview-regenerate.png'),fullPage:true,animations:'disabled'});
 await page.getByTestId('document-preview-task-editor-submit').click();await expect(page.getByTestId('document-preview-detail')).toContainText('预览归属样例');expect(creates).toBe(1);
 await expect(page.locator('.el-table__body-wrapper').getByText('预览归属样例',{exact:true})).toHaveCount(2);await expect(page.getByTestId('document-preview-receipt')).toContainText(other);
});

test('公开分享输错密码后仍能输入正确密码完成预览',async({page})=>{
 await publicBoot(page);let visits=0;
 await page.route('**/api/v1/document/public/shares/OLD/access',route=>{
  visits++;const body=route.request().postDataJSON();
  if(visits===1)return route.fulfill({status:400,contentType:'application/problem+json',body:JSON.stringify({status:400,code:'document.host_share.password_required',title:'需要密码'})});
  if(body.password!=='correct')return route.fulfill({status:403,contentType:'application/problem+json',body:JSON.stringify({status:403,code:'document.host_share.access_denied',title:'密码错误'})});
  return json(route,access('OLD','密码分享文档'));
 });
 await page.route('**/api/v1/document/public/shares/OLD/content',route=>{
  const body=route.request().postDataJSON();expect(body.previewGrant).toBe('fixture-grant');expect(body.accessTypeKey).toBe('preview');expect(body.password).toBeUndefined();
  return route.fulfill({status:200,contentType:'text/plain',body:'controlled'});
 });
 await page.goto('/#/document/share/OLD');await page.getByTestId('document-public-share-password').fill('wrong');await page.getByTestId('document-public-share-submit').click();
 await expect(page.getByText('无法访问该分享',{exact:true})).toBeVisible();await expect(page.getByTestId('document-public-share-password')).toBeVisible();
 await page.getByTestId('document-public-share-password').fill('correct');await page.getByTestId('document-public-share-submit').click();
 await expect(page.getByText('密码分享文档',{exact:true})).toBeVisible();await expect(page.getByTestId('document-public-share-text')).toHaveText('controlled');expect(visits).toBe(3);
});
