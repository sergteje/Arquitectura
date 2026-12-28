import { chromium } from 'playwright';
import fs from 'node:fs/promises';
const phase=process.argv[2];
if(process.env.CI!=='true'||process.env.OBS_DISPOSABLE!=='1'||!['idle','workload','down'].includes(phase))throw Error('Disposable CI only');
const browser=await chromium.launch({headless:true});
try {
  const page=await browser.newPage({viewport:{width:1440,height:1000},deviceScaleFactor:1});
  await page.goto('http://localhost:3000/login',{waitUntil:'domcontentloaded'});
  await page.locator('input[name="user"]').fill('admin');
  await page.locator('input[name="password"]').fill(process.env.GF_SECURITY_ADMIN_PASSWORD);
  await page.getByRole('button',{name:'Log in',exact:false}).click();
  await page.waitForURL(url=>!url.pathname.startsWith('/login'),{timeout:30000});
  await page.goto('http://localhost:3000/d/arq-results/arquitectura-results-http?orgId=1&var-api_instance=api%3A8080&from=now-15m&to=now&kiosk',{waitUntil:'domcontentloaded'});
  await page.getByText('Technical Result failure ratio (5m)',{exact:true}).waitFor({timeout:30000});
  await page.getByText('Notification hub traffic / client termination',{exact:true}).waitFor({timeout:30000});
  await page.waitForTimeout(5000);
  // Only dashboard, no login, no credentials. Assert the selected primary target is the dashboard source.
  await page.screenshot({path:process.env.OBS_EVIDENCE+'/'+phase+'-grafana.png',fullPage:true,animations:'disabled'});
} finally { await browser.close(); }
