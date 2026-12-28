const theme = document.querySelector<HTMLButtonElement>('#theme')!;
const root = document.documentElement;
theme.ariaPressed = String(root.classList.contains('dark'));
theme.onclick = () => {
  const dark = root.classList.toggle('dark');
  theme.ariaPressed = String(dark);
  try { localStorage.setItem('theme', dark ? 'dark' : 'light'); } catch { /* Private browsing. */ }
};

const menu = document.querySelector<HTMLButtonElement>('#menu')!;
const nav = document.querySelector('nav')!;
function setMenu(open: boolean) {
  menu.ariaExpanded = String(open);
  nav.classList.toggle('open', open);
}
menu.onclick = () => {
  const open = menu.ariaExpanded !== 'true';
  setMenu(open);
  if (open) nav.querySelector('a')?.focus();
};
nav.onclick = () => setMenu(false);
document.addEventListener('keydown', event => {
  if (event.key === 'Escape' && menu.ariaExpanded === 'true') {
    setMenu(false);
    menu.focus();
  }
});

const covers = [...document.querySelectorAll<HTMLAnchorElement>('.stack a')];
const current = document.querySelector<HTMLAnchorElement>('#current')!;
let selected = 0;
function show(index: number) {
  selected = (index + covers.length) % covers.length;
  covers.forEach((cover, i) => {
    cover.dataset.place = String((i - selected + covers.length) % covers.length);
    cover.inert = i !== selected;
  });
  current.href = covers[selected].href;
  current.textContent = covers[selected].dataset.name!;
}
show(0);
for (const button of document.querySelectorAll<HTMLButtonElement>('[data-step]')) {
  button.onclick = () => show(selected + Number(button.dataset.step));
}

for (const button of document.querySelectorAll<HTMLButtonElement>('.copy')) {
  const label = button.querySelector('span')!;
  const code = button.closest('.editor')!.querySelector('code')!;
  label.setAttribute('aria-live', 'polite');
  button.onclick = async () => {
    try {
      await navigator.clipboard.writeText(code.textContent);
      button.classList.add('done');
      label.textContent = 'Copied';
    } catch {
      const range = document.createRange();
      range.selectNodeContents(code);
      window.getSelection()?.removeAllRanges();
      window.getSelection()?.addRange(range);
      label.textContent = 'Select and copy';
    }
    setTimeout(() => {
      button.classList.remove('done');
      label.textContent = 'Copy';
    }, 2000);
  };
}
