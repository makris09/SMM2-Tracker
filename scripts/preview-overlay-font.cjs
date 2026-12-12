const path = require('node:path');
const { chromium } = require(require.resolve('playwright', {paths: [process.env.NODE_PATH]}));

(async () => {
  const browser = await chromium.launch({channel: 'msedge', headless: true});
  try {
    const page = await browser.newPage({viewport: {width: 960, height: 300}});
    const base = process.argv[2];
    const kinds = ['title','code','deaths','time','clears','lives'];
    const layout = kinds.map((kind,index)=>({
      Id:kind,Kind:'course-'+kind,X:index%2*480,Y:Math.floor(index/2)*100,Width:480,Height:100,FontPoints:29
    }));
    await page.route('**/api/course-state',route=>route.fulfill({json:{OverlayWidth:960,OverlayHeight:300,OverlayLayout:layout}}));
    await page.goto(new URL('/course-combined.html?demo=1',base).href);
    await page.addStyleTag({content:'body{background:linear-gradient(105deg,#252a32,#a4a8af)}'});
    for(const kind of kinds){
      const frame=page.frameLocator('iframe[data-id="'+kind+'"]');
      await frame.locator('#root[data-visible="true"]').waitFor();
      await frame.locator('#value').evaluate(()=>document.fonts.ready);
    }
    await page.waitForTimeout(500);
    await page.screenshot({path:path.resolve(process.argv[3])});
  } finally { await browser.close(); }
})().catch(err=>{console.error(err);process.exitCode=1;});
