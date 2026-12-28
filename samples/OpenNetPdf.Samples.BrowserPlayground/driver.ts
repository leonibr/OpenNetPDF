import type { Page } from 'playwright';

export function codeEditor(page: Page) {
  return {
    async fill(text: string) {
      const surface = page.locator('#source .monaco-editor');
      await surface.click({position: {x: 92, y: 24}});
      await page.keyboard.press('Control+Home');
      await page.keyboard.press('Control+Shift+End');
      await page.keyboard.press('Backspace');
      // Firefox's Playwright insertText emits duplicate multiline input events.
      // Exercise Monaco's paste handler with one clipboard transaction instead.
      if (text.includes('\n') && page.context().browser()?.browserType().name() === 'firefox') {
        await page.evaluate(value => navigator.clipboard.writeText(value), text);
        await page.keyboard.press('Control+v');
      } else {
        await page.keyboard.insertText(text);
      }
    },
  };
}
