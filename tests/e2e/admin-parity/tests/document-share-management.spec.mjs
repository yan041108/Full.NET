import { expect, test } from '@playwright/test';
import { mockAuthenticatedRefresh } from '../support/authenticated-session.mjs';
const id='019bc2b1-2a40-7cc3-8992-a80de51bf299',other='019bc2b1-2a40-7cc3-8992-a80de51bf298';
const share={id,documentId:id,shareCode:'SHARE-OLD',createdAtUtc:'2026-10-10T00:00:00Z',expireTime:'2026-10-17T00:00:00Z',maxAccessCount:null,accessCount:0,isEnabled:true,version:1,hasPassword:false};
const doc={id,documentNo:'DOC-1',title:'分享验收文档',description:null,categoryId:null,categoryName:null,categoryColor:null,documentType:1,sizeKb:0,thumbnail:null,status:1,accessCount:0,sort:0,lastAccessTime:null,visibilityMode:'host',currentVersion:{id,fileId:id,versionNumber:1,sizeBytes:10,contentHash:'a'.repeat(64),changeDescription:null,createdAtUtc:share.createdAtUtc,uploadedByUserId:id},tags:[],createdAtUtc:'2026-10-10T00:00:00Z',createdByUserId:id,updatedAtUtc:null,updatedByUserId:null,deletedAtUtc:null,deletedByUserId:null,version:1};
const json=(route,value)=>route.fulfill({status:200,contentType:'application/json',body:JSON.stringify(value)});
async function boot(page,library=false){
 await page.addInitScript(()=>localStorage.setItem('fullnet.admin.locale','zh-CN'));
 await page.route('**/api/v1/**',route=>route.fulfill({status:404}));
 await mockAuthenticatedRefresh(page, route=>json(route,{accessToken:'fixture',tokenType:'Bearer',expiresAtUtc:'2099-01-01T00:00:00Z'}));
 const permissions=['document.host_documents.read','document.host_shares.create',...(library?[]:['document.host_shares.read','document.host_shares.update_status'])];
 await page.route('**/api/v1/me',route=>json(route,{id,username:'fixture',displayName:'Host',tenantId:null,actorScope:'host',scope:'host',isSuperAdministrator:false,passwordChangeRequired:false,permissions,sessionId:id,preferredLocale:'zh-CN',profileVersion:1}));
 const routeName=library?'host-document-items':'document-shares',path=library?'/document/host-items':'/document/shares';
 await page.route('**/api/v1/navigation',route=>json(route,[{id:'fixture',parentId:null,routeName,path,componentKey:routeName,title:'文档分享',caption:'',icon:'document',order:1,requiredPermission:library?'document.host_documents.read':'document.host_shares.read',children:[]}]));
 let lists=0;
 await page.route('**/api/v1/document/host/shares?*',route=>{lists++;return json(route,{items:[share],page:1,pageSize:20,total:1});});
 await page.route('**/api/v1/document/host/items?*',route=>{
  const params=new URL(route.request().url()).searchParams;
  const items=library?[doc,{...doc,id:other,documentNo:'DOC-2',title:'第二份文档'}]:[doc,{...doc,id:other,title:'无版本文档',currentVersion:null}];
  return json(route,{items,page:1,pageSize:Number(params.get('pageSize')),total:items.length});
 });
 await page.route('**/api/v1/document/host/tags*',route=>json(route,[]));
 await page.route('**/api/v1/document/host/categories*',route=>json(route,[]));
 await page.goto('/#'+path);
 await expect(page.getByTestId(library?'host-document-item-share':'document-share-create').first()).toBeEnabled();
 if(!library)await expect.poll(()=>lists).toBe(1);
 return()=>lists;
}
async function open(page,library=false){
 await page.getByTestId(library?'host-document-item-share':'document-share-create').first().click();
 if(!library){await page.getByTestId('document-share-document-select').click();await expect(page.getByRole('option')).toHaveCount(1);await page.getByRole('option',{name:'分享验收文档 (DOC-1)',exact:true}).click();}
 return page.getByTestId('document-share-editor-form').locator('input');
}

async function review(page){
 await expect(page.getByTestId('document-share-review')).toBeVisible();
 await expect(page.getByTestId('document-share-editor-submit')).toHaveCount(0);
 await page.getByTestId('document-share-acknowledge').click();
 await expect(page.getByTestId('document-share-editor-submit')).toBeEnabled();
}

test('非法访问上限不发请求，合法整数及有效期边界成功',async({page})=>{
 const lists=await boot(page);let creates=0;
 await page.route('**/api/v1/document/host/shares',route=>{creates++;expect(route.request().postDataJSON()).toMatchObject({documentId:id,validDays:365,maxAccessCount:1});return json(route,{...share,maxAccessCount:1,expireTime:'2027-10-10T00:00:00Z'});});
 const candidates=page.waitForRequest(request=>request.url().includes('/document/host/items?') && new URL(request.url()).searchParams.get('status')==='1');
 await open(page);await candidates;const inputs=page.getByTestId('document-share-editor-form').locator('input');
 await inputs.nth(3).fill('abc');await page.getByTestId('document-share-editor-submit').click();await expect(page.locator('.el-message--warning')).toBeVisible();expect(creates).toBe(0);
 await inputs.nth(1).fill('365');await inputs.nth(3).fill('1');await page.getByTestId('document-share-editor-submit').click();await expect(page.getByRole('dialog')).toHaveCount(0);await expect.poll(lists).toBe(2);expect(creates).toBe(1);
});

test('错配文档回执，主动核对后才能重新提交',async({page})=>{
 const lists=await boot(page);let creates=0;
 await page.route('**/api/v1/document/host/shares',route=>json(route,++creates===1?{...share,documentId:other}:share));
 await open(page);await page.getByTestId('document-share-editor-submit').click();await review(page);expect(lists()).toBe(1);expect(creates).toBe(1);
 await page.getByTestId('document-share-editor-submit').click();await expect(page.getByRole('dialog')).toHaveCount(0);await expect.poll(lists).toBe(2);expect(creates).toBe(2);
});

test('关闭在途创建取消请求，迟到结果不刷新，重开清空密码',async({page})=>{
 const lists=await boot(page);let release,started=false,finished=false,cancelled=false;const pending=new Promise(resolve=>{release=resolve;});
 page.on('requestfailed',request=>{if(request.url().endsWith('/host/shares')&&request.method()==='POST')cancelled=true;});
 await page.route('**/api/v1/document/host/shares',async route=>{started=true;await pending;await json(route,share).catch(()=>{});finished=true;});
 await open(page);await page.getByTestId('document-share-editor-form').locator('input').nth(2).fill('Password@2026');await page.getByTestId('document-share-editor-submit').click();await expect.poll(()=>started).toBe(true);
 await page.getByRole('dialog').getByRole('button',{name:'取消',exact:true}).click();await expect(page.getByRole('dialog')).toHaveCount(0);release();await expect.poll(()=>finished).toBe(true);await expect.poll(()=>cancelled).toBe(true);expect(lists()).toBe(1);await expect(page.locator('.el-message--success')).toHaveCount(0);await expect(page.locator('.el-message--error')).toHaveCount(0);
 await open(page);await expect(page.getByTestId('document-share-review')).toBeVisible();await expect(page.getByTestId('document-share-editor-form').locator('input').nth(2)).toHaveValue('');
});

test('状态更新拒绝其他分享响应，先刷新核实再人工重试',async({page})=>{
 const lists=await boot(page);let updates=0;
 await page.route('**/api/v1/document/host/shares/'+id+'/status',route=>json(route,++updates===1?{...share,id:other}:{...share,isEnabled:false,version:2}));
 await page.getByTestId('document-share-toggle').click();await expect(page.locator('.el-alert--error')).toBeVisible();expect(lists()).toBe(1);
  await expect(page.getByTestId('document-share-toggle')).toBeDisabled(); expect(updates).toBe(1);
  await page.getByRole('button',{name:'刷新',exact:true}).first().click(); await expect.poll(lists).toBe(2);
  await expect(page.getByTestId('document-share-toggle')).toBeEnabled(); expect(updates).toBe(1);
  await page.getByTestId('document-share-toggle').click();await expect.poll(lists).toBe(3);await expect(page.locator('.el-message--success')).toBeVisible();expect(updates).toBe(2);
});

test('离开分享页取消在途状态更新，旧成功不反馈',async({page})=>{
 const lists=await boot(page);let release,started=false,finished=false,cancelled=false;const pending=new Promise(resolve=>{release=resolve;});
 page.on('requestfailed',request=>{if(request.url().endsWith('/status'))cancelled=true;});
 await page.route('**/api/v1/document/host/shares/'+id+'/status',async route=>{started=true;await pending;await json(route,{...share,isEnabled:false,version:2}).catch(()=>{});finished=true;});
 await page.getByTestId('document-share-toggle').click();await expect.poll(()=>started).toBe(true);await page.goto('/#/document/share/PUBLIC');
 // hash 导航结束不保证 Vue 已卸载；先确认旧页面离开，再放行迟到响应以验证取消边界。
 await expect(page.getByTestId('document-share-toggle')).toHaveCount(0);release();await expect.poll(()=>finished).toBe(true);await expect.poll(()=>cancelled).toBe(true);expect(lists()).toBe(1);await expect(page.locator('.el-message--success')).toHaveCount(0);
});

test('文档库仅凭自身读取和分享创建权限完成单项分享',async({page})=>{
 await boot(page,true);let creates=0;await page.route('**/api/v1/document/host/shares',route=>{creates++;expect(route.request().postDataJSON().documentId).toBe(id);return json(route,share);});
 await open(page,true);await expect(page.getByTestId('document-share-document-select')).toHaveCount(0);await page.getByTestId('document-share-editor-submit').click();await expect(page.getByRole('dialog')).toHaveCount(0);expect(creates).toBe(1);await expect(page.locator('.el-message--success')).toBeVisible();
});

test('文档库批量拒绝错配计数，正常部分成功按实际数量反馈',async({page})=>{
 await boot(page,true);let creates=0;
 const results=[{documentId:id,succeeded:true,share,errorCode:null,message:null},{documentId:other,succeeded:false,share:null,errorCode:'denied',message:'拒绝'}];
 await page.route('**/api/v1/document/host/shares/batch',route=>{expect(route.request().postDataJSON().documentIds).toEqual([id,other]);return json(route,{succeededCount:++creates===1?2:1,results});});
 await page.locator('.el-table__header-wrapper .el-checkbox').first().click();await page.getByTestId('host-document-item-batch-share').click();await page.getByTestId('document-share-editor-submit').click();await review(page);expect(creates).toBe(1);
  await page.getByTestId('document-share-editor-submit').click();
  const receipt=page.getByTestId('document-share-batch-receipt');
  await expect(receipt).toBeVisible(); await expect(receipt.locator('.el-alert')).toContainText('1'); await expect(receipt.locator('.el-alert')).toContainText('2');
  await expect(receipt).toContainText('denied'); await expect(receipt.locator('input')).toHaveValue(/SHARE-OLD$/u);
  await expect(page.getByTestId('document-share-editor-submit')).toHaveCount(0); expect(creates).toBe(2);
  await page.getByRole('dialog').getByRole('button',{name:'关闭回执',exact:true}).click(); await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(page).toHaveURL(/document\/host-items$/);
});
