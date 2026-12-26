import {readJson, readTemplate, renderPdf} from './template-automation.mjs';

const [template, data, output] = process.argv.slice(2);
if (!template || !data || !output) {
  console.error('Usage: node render-template.mjs <template.folio.json or template.folio.zip> <data.json> <report.pdf>');
  process.exitCode = 1;
} else {
  try {
    await renderPdf(await readTemplate(template), await readJson(data), output);
    console.log(output);
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
