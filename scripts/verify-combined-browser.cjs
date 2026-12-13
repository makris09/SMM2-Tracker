const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {chromium}=require(require.resolve('playwright',{paths:[process.env.NODE_PATH]}));
const root=path.resolve(__dirname,'..'),out=path.join(root,'docs/verification/20260926-overlay-settings');fs.mkdirSync(out,{recursive:true});
const asset=name=>fs.readFileSync(path.join(root,'src/Smm2ChallengeTracker.App/Assets',name)).toString('base64');
const sprite=asset('mario-death-cutout.png');
const single=fs.readFileSync(path.join(root,'src/Smm2ChallengeTracker.App/Web/course-overlay.html'),'utf8').replace('__MARIO_DEATH__',sprite);
const combined=fs.readFileSync(path.join(root,'src/Smm2ChallengeTracker.App/Web/course-combined.html'),'utf8').replace('__METRIC_DOCUMENT__',()=>JSON.stringify(single).replace(/</g,'\\u003c'));
const item=(Id,Kind,X,Y,Width,Height,FontPoints)=>({Id,Kind,X,Y,Width,Height,FontPoints});
let state={Tracking:false,IsRunning:false,IsCourseActive:true,Pending:false,IsEndless:true,EndlessClears:51,EndlessClearsKnown:true,
 OverlayDirections:{'course-deaths':'none','course-time':'none','course-title':'none'},Course:{Code:'ABC-123-XYZ',Title:'통합 오버레이',Creator:'Mario',Deaths:8,ElapsedSeconds:754},
 OverlayLayout:[item('death','course-deaths',80,80,550,160,72),item('time','course-time',1000,80,800,180,72),item('title','course-title',80,600,1700,200,80),item('clears','course-clears',80,300,650,240,72)]};
(async()=>{const browser=await chromium.launch({channel:'msedge',headless:true});const checks={};
 try{const page=await browser.newPage({viewport:{width:1920,height:1080}});const errors=[];let childPolls=0;
 page.on('pageerror',e=>errors.push(e.message));
 await page.route('http://overlay.test/**',route=>{
  const url=route.request().url();if(url.includes('/api/course-state')){if(route.request().frame().parentFrame())childPolls++;return route.fulfill({contentType:'application/json',body:JSON.stringify(state)})}
  if(url.includes('/fonts/')){
   const name=path.basename(new URL(url).pathname);
   assert.ok(['NotoSansKR-Bold.ttf','Pretendard-Bold.woff2'].includes(name));
   return route.fulfill({contentType:name.endsWith('.woff2')?'font/woff2':'font/ttf',
     path:path.join(root,'src/Smm2ChallengeTracker.App/Assets',name)});
  }
  return route.fulfill({contentType:'text/html',body:url.includes('/course-combined.html')?combined:single});
 });
 await page.goto('http://overlay.test/course-combined.html');
 await page.waitForFunction(()=>document.querySelectorAll('iframe').length===4);
 const frameFor=id=>page.frameLocator('iframe[data-id="'+id+'"]');
 await frameFor('death').locator('#value').filter({hasText:'8'}).waitFor();
 assert.equal(await frameFor('time').locator('#value').textContent(),'00:12:34');
 assert.equal(await frameFor('title').locator('#value').textContent(),'통합 오버레이');
 assert.equal(await frameFor('clears').locator('#value').textContent(),'51클');checks.savedElementsDisplayTogether=true;
 assert.equal(await page.locator('iframe[data-id="death"]').evaluate(el=>el.style.left),'80px');
 assert.equal(await frameFor('death').locator('#value').evaluate(el=>parseFloat(getComputedStyle(el).fontSize)),96);checks.coordinatesAndPointSize=true;
 const deathStyle=await frameFor('death').locator('#value').evaluate(el=>{
  const style=getComputedStyle(el);
  return {stroke:style.webkitTextStrokeWidth,color:style.webkitTextStrokeColor};
 });
 assert.equal(deathStyle.stroke,'5px');
 assert.equal(deathStyle.color,'rgb(0, 0, 0)');
 for(const [name,advance] of [['Noto Sans KR',.62],['Pretendard',.66]]){
  if(name==='Pretendard')state={...state,OverlayFont:name};
  const label=frameFor('title').locator('#value');
  await frameFor('title').locator('body[data-font="'+name+'"]').waitFor({state:'attached'});
  await frameFor('death').locator('body[data-font="'+name+'"]').waitFor({state:'attached'});
  const ink=await label.evaluate(async (el,family)=>{
   const fonts=await document.fonts.load('700 38px "'+family+'"','맵 제목 508클');
   const style=getComputedStyle(el);
   return [style.color,style.webkitTextStrokeColor,style.textShadow,
     style.fontFamily.split(',')[0].includes(family) && fonts.length===1];
  },name);
  assert.deepEqual(ink,['rgb(255, 255, 255)','rgb(0, 0, 0)','none',true]);
  const width=await frameFor('death').locator('.metric-character').first().evaluate(el=>el.getBoundingClientRect().width);
  assert.ok(Math.abs(width-96*advance)<.05);
  checks['embeddedFontAndAdvance:'+name]=true;
  // Compare the visible pixels of the icon and the 8, including the stroke.
  await frameFor('death').locator('#value').evaluate(()=>document.fonts.ready);
  const sample=await page.screenshot({
   path:path.join(out,name.replaceAll(' ','-')+'-death.png'),
   clip:{x:80,y:90,width:270,height:120},omitBackground:true
  });
  const inkBounds=await page.evaluate(async png=>{
   const image=new Image();
   image.src='data:image/png;base64,'+png;
   await image.decode();
   const canvas=document.createElement('canvas');
   canvas.width=image.width;
   canvas.height=image.height;
   const ctx=canvas.getContext('2d');
   ctx.drawImage(image,0,0);
   const pixels=ctx.getImageData(0,0,image.width,image.height).data;
   const groups=[];
   let group;
   for(let x=0;x<image.width;x++){
    let ink=false;
    for(let y=0;y<image.height;y++){
     if(pixels[(y*image.width+x)*4+3]<128)continue;
     if(!group){
      group={top:y,bottom:y};
      groups.push(group);
     }
     group.top=Math.min(group.top,y);
     group.bottom=Math.max(group.bottom,y);
     ink=true;
    }
    if(!ink)group=null;
   }
   return groups;
  },sample.toString('base64'));
  assert.equal(inkBounds.length,3);
  const [icon,,digit]=inkBounds;
  assert.ok(Math.abs(icon.top-digit.top)<=1 && Math.abs(icon.bottom-digit.bottom)<=1,JSON.stringify({name,inkBounds}));
  checks['iconMatchesDigitInkHeight:'+name]=true;
 }
 const stableBefore=await frameFor('death').locator('#value').evaluate(el=>{
  const r=el.getBoundingClientRect(),s=getComputedStyle(el);
  return {x:r.x,y:r.y,font:s.fontSize,cell:el.querySelector('.metric-character').getBoundingClientRect().width};
 });
 assert.ok(stableBefore.cell>0);
 state={...state,Course:{...state.Course,Deaths:11111}};
 await frameFor('death').locator('#value').filter({hasText:'11111'}).waitFor();
 assert.equal(await frameFor('death').locator('.metric-character').first().evaluate(el=>el.getBoundingClientRect().width),stableBefore.cell);checks.digitsHaveEqualAdvance=true;
 const stableAfter=await frameFor('death').locator('#value').evaluate(el=>{const r=el.getBoundingClientRect();return {x:r.x,y:r.y,font:getComputedStyle(el).fontSize}});
 assert.deepEqual(stableAfter,{x:stableBefore.x,y:stableBefore.y,font:stableBefore.font});checks.digitCountDoesNotMoveOrResizeText=true;
 assert.ok((await frameFor('death').locator('#value').evaluate(el=>getComputedStyle(el,'::before').backgroundImage)).includes(sprite));checks.cutoutBytesUsed=true;
 await page.screenshot({path:path.join(out,'combined-1920.png'),omitBackground:true});

 // Place two real browser layers at the same point. The last saved layer is first in the editor.
 const saved=state.OverlayLayout;
 const stacked=saved.map(layer=>layer.Id==='time'?{...layer,X:80}:layer);
 const front=async id=>{
   await page.waitForFunction(expected=>{
     const frames=[...document.querySelectorAll('iframe')];
     for(const frame of frames)frame.style.pointerEvents='auto';
     const top=document.elementFromPoint(100,100)?.dataset.id;
     for(const frame of frames)frame.style.removeProperty('pointer-events');
     return top===expected;
   },id);
 };
 state={...state,OverlayLayout:stacked};
 await front('time');
 await frameFor('death').locator('#root').evaluate(el=>el.dataset.testInstance='beforeReorder');
 state={...state,OverlayLayout:[...stacked].reverse()};
 await front('death');
 assert.equal(await frameFor('death').locator('#root').getAttribute('data-test-instance'),'beforeReorder');
 checks.reorderUpdatesOverlappingLayersWithoutReload=true;
 state={...state,OverlayLayout:saved};
 await page.waitForFunction(()=>document.querySelector('iframe[data-id="time"]').style.left==='1000px');
 state={...state,Pending:true,Course:{...state.Course,Deaths:9}};
 await page.waitForTimeout(650);assert.equal(await frameFor('death').locator('#value').textContent(),'9');
 assert.equal(await frameFor('death').locator('#root').getAttribute('data-visible'),'true');checks.sameMapPendingKeepsDisplay=true;
 await page.setViewportSize({width:960,height:540});
 await page.waitForFunction(()=>getComputedStyle(document.getElementById('stage')).transform==='matrix(0.5, 0, 0, 0.5, 0, 0)');
 assert.equal(await page.locator('#stage').evaluate(el=>getComputedStyle(el).transform),'matrix(0.5, 0, 0, 0.5, 0, 0)');checks.canvasScalesFrom1920=true;
 state={...state,Pending:false,IsCourseActive:false,Course:null};await page.waitForTimeout(650);
 assert.equal(await frameFor('death').locator('#root').getAttribute('data-visible'),'false');
 assert.equal(await frameFor('clears').locator('#value').textContent(),'51클');checks.endCourseHidesOnlyMapElements=true;
 state={...state,OverlayLayout:state.OverlayLayout.filter(x=>x.Id==='clears')};await page.waitForTimeout(650);
 assert.equal(await page.locator('iframe').count(),1);checks.removalPropagatesWithoutRefreshing=true;
 await page.reload();await page.waitForFunction(()=>document.querySelectorAll('iframe').length===1);checks.savedLayoutSurvivesBrowserReload=true;
 state={...state,IsCourseActive:true,Course:{Code:'ABC-123-XYZ',Title:'현재 맵의 긴 제목 표시',Creator:'Mario',Deaths:123,ElapsedSeconds:754},
  OverlayWidth:1280,OverlayHeight:720,OverlayDirections:{'course-code':'none'},
  OverlayLayout:[{...item('auto','course-code',1100,660,150,50,20),AutoSize:true,Center:true}]};
 await page.waitForFunction(()=>document.querySelector('iframe[data-id="auto"]')?.dataset.measuredWidth);
 const autoFrame=frameFor('auto');
 const sizing=await autoFrame.locator('#root').evaluate(el=>({width:el.scrollWidth,height:el.scrollHeight,frameWidth:innerWidth,frameHeight:innerHeight}));
 assert.ok(sizing.width<=sizing.frameWidth&&sizing.height<=sizing.frameHeight,JSON.stringify(sizing));checks.autoSizePreventsSavedSmallBoxClipping=true;
 await page.setViewportSize({width:1920,height:1080});await page.waitForFunction(()=>getComputedStyle(document.getElementById('stage')).transform==='matrix(1.5, 0, 0, 1.5, 0, 0)');
 const bounds=await page.locator('iframe[data-id="auto"]').boundingBox();assert.ok(bounds.x+bounds.width<=1921&&bounds.y+bounds.height<=1081);checks.configuredResolutionScalesAndKeepsElementsInside=true;
 state={...state,OverlayLayout:[{...item('center','course-code',200,100,600,200,20),Center:true}]};
 await page.waitForFunction(()=>document.querySelector('iframe[data-id="center"]'));
 await frameFor('center').locator('#value').filter({hasText:'ABC-123-XYZ'}).waitFor();
 const centered=await frameFor('center').locator('#root').evaluate(el=>{const r=el.getBoundingClientRect();return {x:r.x+r.width/2,y:r.y+r.height/2,w:innerWidth,h:innerHeight}});
 assert.ok(Math.abs(centered.x-centered.w/2)<2&&Math.abs(centered.y-centered.h/2)<2,JSON.stringify(centered));checks.contentCentersInsideBox=true;
 const placed=await page.locator('iframe[data-id="center"]').boundingBox();assert.ok(Math.abs(placed.x-300)<1&&Math.abs(placed.y-150)<1);checks.savedCoordinatesMapExactlyToConfiguredCanvas=true;
 await page.setViewportSize({width:1280,height:720});await page.waitForTimeout(100);await page.screenshot({path:path.join(out,'combined-configured-resolution.png'),omitBackground:true});
 state={...state,OverlayLayout:[
   {...item('rightFixed','course-code',200,100,600,200,20),AlignRight:true},
   {...item('rightAuto','course-clears',960,500,220,80,26),AlignRight:true,AutoSize:true}
 ],EndlessClears:99,EndlessClearsKnown:true};
 await frameFor('rightFixed').locator('#value').filter({hasText:'ABC-123-XYZ'}).waitFor();
 const gap=await frameFor('rightFixed').locator('#root').evaluate(el=>innerWidth-el.getBoundingClientRect().right);
 assert.ok(Math.abs(gap)<1);checks.fixedTextAlignsRight=true;
 const rightEdge=async digits=>{
   await frameFor('rightAuto').locator('#value').filter({hasText:digits}).waitFor();
   await page.waitForFunction(()=>document.querySelector('iframe[data-id="rightAuto"]')?.dataset.measuredWidth);
   const box=await page.locator('iframe[data-id="rightAuto"]').boundingBox();
   assert.ok(Math.abs(box.x+box.width-1180)<1);
   return box.width;
 };
 const beforeChange=await rightEdge('99클');
 state={...state,EndlessClears:100};
 await page.waitForFunction(w=>Number(document.querySelector('iframe[data-id="rightAuto"]').dataset.measuredWidth)>w,beforeChange);
 assert.ok((await rightEdge('100클'))>beforeChange);checks.dynamicCounterKeepsRightEdge=true;
 assert.equal(childPolls,0);checks.onlyParentPollsApi=true;
 await page.setViewportSize({width:760,height:180});
 state={...state,OverlayWidth:760,OverlayHeight:180,IsCourseActive:true,IsEndless:true,EndlessClears:50,Course:{...state.Course,Attempt:2},OverlayLayout:[]};
 for(const [i,kind] of ['clears','attempt','time'].entries()){
  for(const [j,y] of [7,96].entries())state.OverlayLayout.push(item(kind+j,'course-'+kind,[12,190,385][i],y,[175,190,360][i],82,34));
 }
 await page.addStyleTag({content:'body{background:linear-gradient(to bottom,#262938 50%,#eef0f5 50%)}'});
 await frameFor('clears1').locator('#value').filter({hasText:'50클'}).waitFor();
 await frameFor('attempt0').locator('#value').filter({hasText:'2회차'}).waitFor();
 for(const [id,text] of [['clears1','50클'],['attempt0','2회차']]){
  const glyphSizes=await frameFor(id).locator('#value > span > span').evaluateAll(cells=>cells.map(c=>getComputedStyle(c).fontSize));
  assert.equal(glyphSizes.length,text.length);
  assert.equal(new Set(glyphSizes).size,1);
 }
 checks.koreanUnitsUseConfiguredFontSize=true;
 for(const f of page.frames().filter(f=>f.parentFrame()))await f.evaluate(()=>document.fonts.ready);
 await page.waitForTimeout(550);
 await page.screenshot({path:path.join(out,'korean-counter-preview.png')});
 assert.deepEqual(errors,[]);
 fs.writeFileSync(path.join(out,'combined-browser.json'),JSON.stringify({verifiedAt:new Date().toISOString(),checks,errors},null,2));console.log(JSON.stringify(checks));
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
