import { chromium } from 'playwright';
import fs from 'node:fs/promises';
const phase=process.argv[2];
if(process.env.CI!=='true'||process.env.OBS_DISPOSABLE!=='1'||!['idle','cold','warm','down'].includes(phase))throw Error('Disposable CI only');
const browser=await chromium.launch({headless:true});
const sizes=[['desktop',1440,1000],['tablet',800,1024],['mobile',390,844]];
const measurements=[];
const titles=['Technical % (5m)','Expected % (5m)','Cancelled % (5m)','Results/s (5m)','Latency p50 / p95','Samples / outcomes','API','Counters','Outcomes by error type','Result percentiles','HTTP API status','HTTP p95 by route','Hub status / 499','HTTP route samples'];
const captureGroups={
  'Technical % (5m)':'ratios',
  'Latency p50 / p95':'latency',
  'API':'health',
  'Outcomes by error type':'outcomes',
  'HTTP API status':'http',
  'Hub status / 499':'hub'
};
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
    await page.getByText(titles[0],{exact:true}).waitFor({timeout:30000});
    // Native Grafana lazily renders offscreen panels. Actually visit each section at the
    // real viewport; mobile additionally records viewport-sized captures as a user scrolls.
    for(const title of titles){
      const heading=page.getByText(title,{exact:true}).first();
      await heading.waitFor({timeout:30000});
      await heading.evaluate(element=>element.scrollIntoView({block:'start',inline:'nearest',behavior:'instant'}));
      await page.waitForTimeout(name==='mobile'?1200:500);
      if(title==='API') await page.getByText(phase==='down'?'DOWN':'UP',{exact:true}).waitFor({timeout:15000});
      if(title==='Counters' && phase!=='down') await page.getByText('12/12 ready',{exact:true}).waitFor({timeout:15000});
      if(name==='mobile' && title in captureGroups){
        await page.waitForTimeout(1000);
        await page.screenshot({path:process.env.OBS_EVIDENCE+'/'+phase+'-mobile-'+captureGroups[title]+'.png',animations:'disabled'});
      }
    }
    // Return to the top once all panels have actually entered the viewport.
    await page.getByText(titles[0],{exact:true}).first().evaluate(element=>element.scrollIntoView({block:'start',inline:'nearest',behavior:'instant'}));
    await page.waitForTimeout(2000);
    const dimensions=await page.evaluate(()=>({viewportWidth:window.innerWidth,viewportHeight:window.innerHeight,
      documentWidth:document.documentElement.scrollWidth,documentHeight:document.documentElement.scrollHeight}));
    if(dimensions.documentWidth>dimensions.viewportWidth)throw Error('Dashboard horizontal overflow at '+name);
    measurements.push({name,...dimensions,visitedPanelTitles:titles.length});
    await page.screenshot({path:process.env.OBS_EVIDENCE+'/'+phase+'-'+name+'-grafana.png',fullPage:true,animations:'disabled'});
  }
  await fs.writeFile(process.env.OBS_EVIDENCE+'/'+phase+'-viewports.json',JSON.stringify(measurements,null,2));
} finally { await browser.close(); }
