import { chromium } from 'playwright';
import fs from 'node:fs/promises';
const phase=process.argv[2];
if(process.env.CI!=='true'||process.env.OBS_DISPOSABLE!=='1'||!['idle','cold','warm','down'].includes(phase))throw Error('Disposable CI only');
const browser=await chromium.launch({headless:true});
const sizes=[['desktop',1440,1000],['tablet',800,1024],['mobile',390,844]];
const measurements=[];
try {
  const page=await browser.newPage({viewport:{width:1440,height:1000},deviceScaleFactor:1});
  await page.goto('http://localhost:3000/login',{waitUntil:'domcontentloaded'});
  await page.locator('input[name="user"]').fill('admin');
  await page.locator('input[name="password"]').fill(process.env.GF_SECURITY_ADMIN_PASSWORD);
  await page.getByRole('button',{name:'Log in',exact:false}).click();
  await page.waitForURL(url=>!url.pathname.startsWith('/login'),{timeout:30000});
  for(const [name,width,height] of sizes){
    await page.setViewportSize({width,height});
    await page.goto('http://localhost:3000/d/arq-results/arquitectura-results-http?orgId=1&var-api_instance=api%3A8080&from=now-15m&to=now&kiosk',{waitUntil:'domcontentloaded'});
    await page.getByText('Technical Result failure ratio (5m)',{exact:true}).waitFor({timeout:30000});
    await page.getByText('Notification hub traffic / client termination',{exact:true}).waitFor({timeout:30000});
    await page.waitForTimeout(3000);
    const dimensions=await page.evaluate(()=>({viewportWidth:window.innerWidth,viewportHeight:window.innerHeight,
      documentWidth:document.documentElement.scrollWidth,documentHeight:document.documentElement.scrollHeight}));
    measurements.push({name,...dimensions});
    await page.screenshot({path:process.env.OBS_EVIDENCE+'/'+phase+'-'+name+'-grafana.png',fullPage:true,animations:'disabled'});
  }
  await fs.writeFile(process.env.OBS_EVIDENCE+'/'+phase+'-viewports.json',JSON.stringify(measurements,null,2));
} finally { await browser.close(); }
