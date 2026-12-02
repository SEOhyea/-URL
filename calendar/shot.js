const { chromium } = require('playwright');
(async () => {
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 1400, height: 800 }, deviceScaleFactor: 2 });
  await p.goto('file://' + __dirname + '/calendar.html');
  await p.screenshot({ path: __dirname + '/집안일_달력_2026_12.png', fullPage: true });
  await b.close();
})();
