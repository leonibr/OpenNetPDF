import { defineConfig } from 'astro/config';

export default defineConfig({
  publicDir: '../artifacts/site-public',
  outDir: '../artifacts/site',
  base: process.env.SITE_BASE || '/',
});
