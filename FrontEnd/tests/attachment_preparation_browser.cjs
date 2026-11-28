const assert = require('node:assert/strict');
const path = require('node:path');
const { build } = require('esbuild');
const { chromium } = require('playwright');

// Exercise the real React hook with deliberately out-of-order preparation completions.
async function run() {
  const bundle = await build({
    absWorkingDir: path.resolve(__dirname, '..'), bundle: true, write: false, platform: 'browser',
    define: { 'process.env.NODE_ENV': '"production"' },
    stdin: { resolveDir: path.resolve(__dirname, '..'), contents: `
      import React from 'react';
      import { createRoot } from 'react-dom/client';
      import { flushSync } from 'react-dom';
      import useDraft from './src/hooks/useAttachmentPreparation';
      const root = createRoot(document.body.appendChild(document.createElement('div')));
      function Fixture({scope}) { window.draft = useDraft(scope); return null; }
      window.scope = scope => flushSync(() => root.render(React.createElement(Fixture, {scope})));
      window.jobs = [];
      window.scope('A/open');
    ` },
    plugins: [{ name: 'controlled-preparation', setup(builder) {
      builder.onResolve({ filter: /^api\/emg$/ }, () => ({ path: 'prepare', namespace: 'fixture' }));
      builder.onLoad({ filter: /.*/, namespace: 'fixture' }, () => ({ contents: `
        export const prepareEmgAttachment = (original, {preserveOriginal}) => new Promise(resolve => {
          window.jobs.push(() => {
            const file = preserveOriginal ? original : new File(['small'], original.name, {type:original.type});
            resolve({file, originalBytes:original.size, preparedBytes:file.size, compressed:!preserveOriginal,
              status:preserveOriginal ? 'unchanged' : 'compressed'});
          });
        });
      ` }));
    } }]
  });
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    await page.setContent('<main></main>');
    await page.addScriptTag({ content: bundle.outputFiles[0].text });
    const results = await page.evaluate(async () => {
      const tick = () => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
      const image = name => new File([new Uint8Array(3 * 1024 * 1024)], name, {type:'image/jpeg'});
      const first = image('invoice.jpg'), second = image('drawing.jpg');
      const results = {};
      void draft.select([first], true);
      results.immediateSaveBlocked = !draft.beginSubmit();
      void draft.select([second], true);
      await tick();
      results.immediateOriginals = draft.preparing && draft.entries[0].original === first && draft.entries[1].original === second;
      draft.changeQuality(true); draft.changeQuality(false); draft.changeQuality(true);
      draft.remove(0);
      jobs.splice(0).reverse().forEach(resolve => resolve());
      await tick();
      results.latestQualityAndRemoval = !draft.preparing && draft.entries.length === 1 &&
        draft.entries[0].result.file === second && draft.entries[0].result.preparedBytes === second.size;
      results.doubleSave = draft.beginSubmit() && !draft.beginSubmit();
      draft.endSubmit();
      void draft.select([first]); scope('A/closed'); scope('A/open');
      jobs.splice(0).forEach(resolve => resolve());
      await tick();
      results.closedDraftDiscarded = !draft.entries.length && !draft.originalQuality;
      void draft.select([first]); scope('B/open');
      void draft.select([second]); jobs.splice(0).reverse().forEach(resolve => resolve());
      await tick();
      results.projectSwitch = draft.entries.length === 1 && draft.entries[0].original === second &&
        draft.entries[0].result.preparedBytes === draft.entries[0].result.file.size;
      return results;
    });
    for (const [scenario, passed] of Object.entries(results)) { assert.ok(passed, scenario); console.log('PASS', scenario); }
  } finally { await browser.close(); }
}
run().catch(error => { console.error(error); process.exitCode = 1; });
