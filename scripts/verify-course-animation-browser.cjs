const fs=require('node:fs');
const path=require('node:path');
const assert=require('node:assert/strict');
const {chromium}=require(require.resolve('playwright',{paths:[process.env.NODE_PATH]}));
const root=path.resolve(__dirname,'..');
const reportDir=path.resolve(process.argv[2]);
fs.mkdirSync(reportDir,{recursive:true});
const html=fs.readFileSync(path.join(root,'src/Smm2ChallengeTracker.App/Web/course-overlay.html'),'utf8')
 .replace('/fonts/NotoSansKR-Bold.ttf','data:font/ttf;base64,'+
  fs.readFileSync(path.join(root,'src/Smm2ChallengeTracker.App/Assets/NotoSansKR-Bold.ttf')).toString('base64'))
 .replace('__MARIO_DEATH__',fs.readFileSync(path.join(root,'src/Smm2ChallengeTracker.App/Assets/mario-death-cutout.png')).toString('base64'));
// Wait for the rendered value even on a busy streaming PC.
async function waitForOpacity(page, target) {
  await page.waitForFunction(expected => {
    const opacity=Number(getComputedStyle(document.getElementById('root')).opacity);
    return opacity===expected;
  }, target, {timeout:3000});
}
const state=direction=>({Tracking:true,IsRunning:true,IsCourseActive:true,Pending:false,IsEndless:false,
 ServerTime:new Date().toISOString(),LastFrameAt:new Date().toISOString(),OverlayDirections:{'course-title':direction},
 Course:{Title:'지금 플레이하는 맵',Code:'ABC-123-XYZ',Creator:'maker',ElapsedSeconds:12,Deaths:3}});
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true});
 const checks={};
 try {
  for(const direction of ['left','right','up','down']){
   const page=await browser.newPage({viewport:{width:640,height:200}});
   await page.route('http://overlay.test/**',route=>route.request().url().includes('/api/')?
    route.fulfill({contentType:'application/json',body:JSON.stringify({Course:null,IsCourseActive:false})}):
    route.fulfill({contentType:'text/html',body:html}));
   await page.goto('http://overlay.test/course-title.html');
   await page.evaluate(()=>{window.fetch=()=>new Promise(()=>{});});
   await page.evaluate(data=>render(data),state(direction));
   const entering=await page.locator('#root').evaluate(el=>{const c=getComputedStyle(el);return {opacity:Number(c.opacity),matrix:c.transform};});
   const matrix=entering.matrix.match(/matrix\(([^)]+)\)/)[1].split(',').map(Number);
   assert.ok(entering.opacity<1);
   assert.ok(direction==='left'?matrix[4]<0:direction==='right'?matrix[4]>0:direction==='up'?matrix[5]<0:matrix[5]>0,JSON.stringify({direction,entering}));
   await waitForOpacity(page,1);
   if(direction==='right')await page.screenshot({path:path.join(reportDir,'overlay-visible.png'),omitBackground:true});
   await page.evaluate(data=>render({...data,IsCourseActive:false,IsRunning:false}),state(direction));
   await page.waitForTimeout(120);
   const leaving=await page.locator('#root').evaluate(el=>({opacity:Number(getComputedStyle(el).opacity),text:el.textContent}));
   assert.ok(leaving.opacity>0&&leaving.opacity<1);
   assert.ok(leaving.text.includes('지금 플레이하는 맵'));
   if(direction==='right')await page.screenshot({path:path.join(reportDir,'overlay-leaving.png'),omitBackground:true});
   await waitForOpacity(page,0);
   await page.evaluate(data=>render(data),state(direction));
   await waitForOpacity(page,1);
   checks[direction+'EntryExitReentry']=true;await page.close();
  }
  for (const [key,field,direction] of [['course-title','Title','left'],['course-creator','Creator','down']]) {
    const page=await browser.newPage({viewport:{width:800,height:200}});
    const data=state(direction);
    data.OverlayDirections={[key]:direction};
    const name=data.Course[field];
    data.Course[field]='';
    data.Course.NamesPending=true;
    await page.route('http://overlay.test/**',route=>route.request().url().includes('/api/')
      ? route.fulfill({json:data}) : route.fulfill({contentType:'text/html',body:html}));
    await page.goto('http://overlay.test/'+key+'.html');
    await page.waitForFunction(()=>document.getElementById('value').textContent==='');
    await page.evaluate(()=>{window.fetch=()=>new Promise(()=>{});});
    const show=()=>page.evaluate(data=>render(data),data);
    const root=page.locator('#root');
    assert.equal(await root.getAttribute('data-visible'),'false');
    assert.equal(await root.evaluate(el=>el.getAnimations().length),0);

    data.Course[field]=name;
    data.Course.NamesPending=false;
    await show();
    const entering=await root.evaluate(el=>{
      const style=getComputedStyle(el);
      const matrix=new DOMMatrix(style.transform);
      return {opacity:Number(style.opacity),x:matrix.m41,y:matrix.m42};
    });
    assert.ok(entering.opacity<1 && (direction==='left'?entering.x<0:entering.y>0));
    await waitForOpacity(page,1);
    assert.equal(await page.locator('#value').textContent(),name);
    data.Course.NamesPending=true;
    data.Course.Deaths++;
    await show();
    assert.equal(await root.evaluate(el=>getComputedStyle(el).opacity),'1');
    assert.equal(await root.evaluate(el=>el.getAnimations().length),0);
    checks[field+'WaitsForTextAndSkipsRetry']=true;
    await page.close();
  }
  const page=await browser.newPage({viewport:{width:800,height:400}});
  await page.route('http://overlay.test/**',route=>route.request().url().includes('/api/')?
   route.fulfill({contentType:'application/json',body:JSON.stringify({Course:null,IsCourseActive:false})}):route.fulfill({contentType:'text/html',body:html}));
  await page.goto('http://overlay.test/course-deaths.html');
  await page.evaluate(()=>{window.fetch=()=>new Promise(()=>{});});
  const sample={...state('left'),OverlayDirections:{'course-deaths':'none'}};
  await page.evaluate(data=>render(data),sample);
  const measured=await page.locator('#root').evaluate(el=>({w:el.scrollWidth,h:el.scrollHeight,font:parseFloat(getComputedStyle(document.getElementById('value')).fontSize),opacity:getComputedStyle(el).opacity}));
  // The overlay uses a fixed 64px default to keep the counter anchored.
  assert.ok(measured.w>0&&measured.w<=800&&measured.h>0&&measured.h<=400,JSON.stringify(measured));
  assert.equal(measured.font,64);
  await page.evaluate(data=>render({...data,Course:{...data.Course,Deaths:1000}}),sample);
  const wider=await page.locator('#root').evaluate(el=>({w:el.scrollWidth,h:el.scrollHeight,font:parseFloat(getComputedStyle(document.getElementById('value')).fontSize)}));
  assert.deepEqual(wider,{w:measured.w,h:measured.h,font:measured.font});
  assert.equal(measured.opacity,'1');
  await page.screenshot({path:path.join(reportDir,'auto-size-deaths.png'),omitBackground:true});
  checks.fixedCounterFits800x400=true;
  await page.evaluate(data=>render({...data,Pending:true}),sample);
  assert.equal(await page.locator('#root').getAttribute('data-visible'),'true');
  checks.sameCourseOcrDoesNotHide=true;
  await page.evaluate(data=>render({...data,OverlayFontPoints:{'course-deaths':72}}),sample);
  assert.equal(await page.locator('#value').evaluate(el=>parseFloat(getComputedStyle(el).fontSize)),96);
  checks.points72Equals96Pixels=true;
  await page.evaluate(data=>render({...data,IsCourseActive:false}),sample);
  assert.equal(await page.locator('#root').evaluate(el=>getComputedStyle(el).opacity),'0');
  checks.noEffectHidesImmediately=true;
  sample.OverlayDirections['course-deaths']='fade';
  await page.evaluate(data=>render(data),sample);
  await waitForOpacity(page,1);
  await page.evaluate(data=>render({...data,IsCourseActive:false}),sample);await page.waitForTimeout(150);
  const fade=await page.locator('#root').evaluate(el=>({opacity:Number(getComputedStyle(el).opacity),transform:getComputedStyle(el).transform}));
  assert.ok(fade.opacity>0&&fade.opacity<1);assert.equal(fade.transform,'matrix(1, 0, 0, 1, 0, 0)');
  checks.fadeHasNoMovement=true;
  await page.close();
  fs.writeFileSync(path.join(reportDir,'browser-animation.json'),JSON.stringify({verifiedAt:new Date().toISOString(),checks,errors:[]},null,2));
  console.log(JSON.stringify(checks));
 }finally{await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
