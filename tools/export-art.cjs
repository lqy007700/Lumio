// Optional artwork export from the original prototype. Requires playwright-core and Chrome.
const { chromium } = require('playwright-core');
const fs = require('node:fs');
const path = require('node:path');
const { pathToFileURL } = require('node:url');
const assets = path.join(__dirname, '../Lumio/Assets');
(async () => {
  const browser = await chromium.launch({channel:'chrome'});
  try {
    const page = await browser.newPage({deviceScaleFactor: 3, viewport:{width:900,height:600}});
    await page.goto(pathToFileURL(path.resolve(__dirname,'../index.html')).href);
    await page.addStyleTag({content:`* {transition:none!important;animation:none!important} body>* {visibility:hidden} svg.landscape, svg.landscape *, svg.logo, svg.logo * {visibility:visible}`});
    await page.evaluate(() => {
      const art = document.querySelector('.landscape');
      art.style.cssText += ';position:fixed;left:0;top:0;width:356px;height:183px;z-index:1';
      document.querySelector('.lumio').append(art);
    });
    for (const level of [10,24,34,44,54,72,88,100]) {
      await page.locator('#brightness').evaluate((el,n)=>{el.value=n;el.dispatchEvent(new Event('input'))},level);
      await page.screenshot({path:path.join(assets,`Sky${level}.png`),clip:{x:0,y:0,width:356,height:183}});
    }
    const icons = await browser.newPage({viewport:{width:512,height:512}});
    await icons.goto(page.url());
    await icons.addStyleTag({content:`html,body{background:transparent!important}body>*{visibility:hidden}svg.logo,svg.logo *{visibility:visible}svg.logo{position:fixed;top:0;left:0}`});
    await icons.evaluate(()=>document.body.replaceChildren(document.querySelector('#logo').closest('svg'),document.querySelector('svg.logo')));
    const sizes = [16,20,24,32,40,48,64,128,256];
    const head = Buffer.alloc(6+16*sizes.length), parts=[head];
    head.writeUInt16LE(1,2);head.writeUInt16LE(sizes.length,4);
    let offset=head.length;
    for(const [i,n] of sizes.entries()) {
      await icons.locator('svg.logo').evaluate((svg,n)=>{svg.style.width=svg.style.height=n+'px'},n);
      const png=await icons.screenshot({omitBackground:true,clip:{x:0,y:0,width:n,height:n}});
      const p=6+16*i;head[p]=head[p+1]=n%256;head.writeUInt16LE(1,p+4);head.writeUInt16LE(32,p+6);
      head.writeUInt32LE(png.length,p+8);head.writeUInt32LE(offset,p+12);parts.push(png);offset+=png.length;
    }
    fs.writeFileSync(path.join(assets,'Lumio.ico'), Buffer.concat(parts));
  } finally {await browser.close()}
})();
