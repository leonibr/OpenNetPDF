import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import { once } from 'node:events';
import { createReadStream, readFileSync } from 'node:fs';
import { stat, writeFile } from 'node:fs/promises';
import { get } from 'node:http';
import { resolve } from 'node:path';
import { createInterface } from 'node:readline';
import { setTimeout as delay } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

const database = process.argv[2];
const reportFile = process.argv[3];
const readMode = process.argv[4];
if (!database || !reportFile || (readMode && !['framework', 'direct', 'buffered'].includes(readMode))) {
  throw new Error('Usage: npm test -- <seeded database path> <report path> [framework|direct|buffered]');
}

const size = 500_000_000;
const fileName = 'sqlite-500mb.pdf';
const bufferingGuard = 128 * 1024 * 1024;
const assembly = process.env.SQLITE_DOWNLOAD_ASSEMBLY
  ?? fileURLToPath(new URL('./bin/Release/net10.0/OpenNetPdf.Tests.SqliteBrowserDownload.dll', import.meta.url));

const executable = process.env.SQLITE_DOWNLOAD_EXECUTABLE;
const server = spawn(executable ?? 'dotnet', [
  ...(executable ? [] : [assembly]), 'serve', resolve(database), ...(readMode ? [readMode] : []),
], {
  stdio: ['ignore', 'pipe', 'inherit'],
});
const closed = once(server, 'close');
let browser;

try {
  const url = await readServerAddress();
  const getStats = async () => {
    const response = await fetch(new URL('/stats', url), { signal: AbortSignal.timeout(5000) });
    assert.equal(response.status, 200);
    return response.json();
  };

  const metadata = await getStats();
  assert.equal(metadata.bytes, size);
  assert.equal(metadata.readMode, readMode ?? 'direct');
  assert.match(metadata.sha256, /^[a-f0-9]{64}$/);
  await checkHeaders(url);

  browser = await chromium.launch({ headless: true });
  const context = await browser.newContext({ acceptDownloads: true });
  const page = await context.newPage();
  await page.goto(url.href);
  let warmup;
  if (process.env.SQLITE_DOWNLOAD_WARMUP === '1') {
    const sample = startMemorySampler(server.pid);
    try {
      const response = await fetch(new URL('/download', url), { headers: { Range: 'bytes=0-4194303' } });
      assert.equal(response.status, 206);
      let received = 0;
      for await (const chunk of response.body) received += chunk.length;
      assert.equal(received, 4 * 1024 * 1024);
      await waitForIdle(getStats);
    } finally {
      sample.stop();
    }
    warmup = sample.result();
  }
  const measurements = [];
  for (let iteration = 1; iteration <= 3; iteration++) {
    const before = await getStats();
    const sample = startMemorySampler(server.pid);
    let download;
    let downloadedPath;
    let elapsedMs;
    try {
      const start = performance.now();
      [download] = await Promise.all([
        page.waitForEvent('download', { timeout: 60_000 }),
        page.getByRole('link', { name: 'Download 500 MB PDF' }).click(),
      ]);
      downloadedPath = await download.path();
      elapsedMs = performance.now() - start;
    } finally {
      sample.stop();
    }
    const after = await waitForIdle(getStats);
    const memory = sample.result();
    assert.equal(after.completed, before.completed + 1);
    const managedAllocatedBytes = after.allocatedBytes - before.allocatedBytes;
    if (readMode === 'buffered') {
      assert.ok(managedAllocatedBytes >= size, 'Buffered control did not allocate the complete payload');
    } else {
      assert.ok(managedAllocatedBytes < bufferingGuard, 'Request allocated enough managed memory to indicate possible buffering');
      assert.ok(memory.peakRssBytes - memory.startRssBytes < bufferingGuard,
        'Server RSS grew enough to indicate possible full-file buffering');
      assert.ok(memory.processHighWaterRssBytes < size, 'Total server RSS reached the fixture size');
    }
    assert.equal(download.suggestedFilename(), fileName);
    assert.equal(await download.failure(), null);
    assert.equal((await stat(downloadedPath)).size, size);
    let signature = '';
    for await (const chunk of createReadStream(downloadedPath, { end: 7, encoding: 'ascii' })) signature += chunk;
    assert.equal(signature, '%PDF-1.7');
    assert.equal(await hashFile(downloadedPath), metadata.sha256);
    if (iteration === 1) {
      await checkRanges(url, downloadedPath, metadata.sha256);
    }
    await download.delete();
    measurements.push({
      iteration,
      elapsedMs,
      megabytesPerSecond: size / elapsedMs / 1000,
      ...memory,
      managedAllocatedBytes,
      managedHeapBeforeBytes: before.managedHeapBytes,
      managedHeapAfterBytes: after.managedHeapBytes,
      sqlitePagerBytes: after.sqlitePagerBytes,
    });
  }

  const bodyLatency = await measureBodyLatency(url, getStats, metadata.sha256);
  const pausedClient = await checkPausedClient(url, getStats, server.pid);
  const headDisposition = await checkHeaders(url);
  assert.equal(await checkHeaders(url, 'GET'), headDisposition);
  await waitForIdle(getStats);
  await context.close();

  const report = {
    payloadBytes: size,
    sha256: metadata.sha256,
    sqliteFileBytes: (await stat(database)).size,
    sqlitePageBytes: metadata.pageSize,
    readMode: metadata.readMode,
    pageCacheKib: metadata.pageCacheKib,
    batchKib: metadata.batchKib,
    serverGc: metadata.serverGc,
    warmup,
    chromium: browser.version(),
    measurements,
    bodyLatency,
    pausedClient,
    server: process.platform,
    transport: 'loopback HTTP',
  };
  await writeFile(reportFile, JSON.stringify(report, null, 2) + '\n');
  console.log(JSON.stringify(report, null, 2));
} finally {
  try {
    await browser?.close();
  } finally {
    if (server.exitCode === null && server.signalCode === null) server.kill();
    await closed;
  }
}

async function readServerAddress() {
  const lines = createInterface({ input: server.stdout });
  const deadline = setTimeout(() => lines.close(), 15_000);
  try {
    for await (const line of lines) {
      if (line.startsWith('READY ')) {
        const url = new URL(line.slice(6));
        assert.equal(url.hostname, '127.0.0.1');
        return url;
      }
    }
    throw new Error('The local server did not report a listening address');
  } finally {
    clearTimeout(deadline);
    lines.close();
  }
}

async function checkHeaders(baseUrl, method = 'HEAD') {
  const response = await fetch(new URL('/download', baseUrl), { method });
  await response.body?.cancel();
  assert.equal(response.status, 200);
  assert.equal(response.headers.get('content-length'), String(size));
  assert.equal(response.headers.get('content-type'), 'application/pdf');
  assert.equal(response.headers.get('accept-ranges'), 'bytes');
  const disposition = response.headers.get('content-disposition');
  assert.match(disposition, /^attachment; filename=sqlite-500mb\.pdf; filename\*=UTF-8''sqlite-500mb\.pdf$/);
  assert.equal(response.headers.get('content-encoding'), null);
  return disposition;
}

async function checkRanges(baseUrl, downloadedFile, digest) {
  const url = new URL('/download', baseUrl);
  const start = 321_000_000;
  const end = start + 65_535;
  const response = await fetch(url, {
    headers: { Range: `bytes=${start}-${end}`, 'If-Range': `"${digest}"` },
  });
  assert.equal(response.status, 206);
  assert.equal(response.headers.get('content-range'), `bytes ${start}-${end}/${size}`);
  assert.equal(response.headers.get('content-length'), String(end - start + 1));
  const ranged = Buffer.from(await response.arrayBuffer());
  assert.equal(createHash('sha256').update(ranged).digest('hex'), await hashFile(downloadedFile, { start, end }));

  const invalid = await fetch(url, { headers: { Range: `bytes=${size}-` } });
  assert.equal(invalid.status, 416);
  assert.equal(invalid.headers.get('content-range'), `bytes */${size}`);
  await invalid.body?.cancel();

  const unchanged = await fetch(url, { headers: { 'If-None-Match': `"${digest}"` } });
  assert.equal(unchanged.status, 304);
  const precondition = await fetch(url, { headers: { 'If-Match': '"another-version"' } });
  assert.equal(precondition.status, 412);
  await precondition.body?.cancel();
}

async function hashFile(path, options) {
  const hash = createHash('sha256');
  for await (const chunk of createReadStream(path, options)) hash.update(chunk);
  return hash.digest('hex');
}

async function waitForIdle(getStats) {
  for (let i = 0; i < 40; i++) {
    const stats = await getStats();
    if (stats.active === 0) return stats;
    await delay(50);
  }
  throw new Error('Download did not release its request resources');
}

async function measureBodyLatency(baseUrl, getStats, expectedDigest) {
  const before = await getStats();
  const start = performance.now();
  let bytes = 0;
  let firstBodyMs;
  const hash = createHash('sha256');
  const response = await fetch(new URL('/download', baseUrl), { signal: AbortSignal.timeout(60_000) });
  assert.equal(response.status, 200);
  for await (const chunk of response.body) {
    firstBodyMs ??= performance.now() - start;
    bytes += chunk.length;
    hash.update(chunk);
  }
  const elapsedMs = performance.now() - start;
  const after = await waitForIdle(getStats);
  assert.equal(after.completed, before.completed + 1);
  assert.equal(bytes, size);
  assert.equal(hash.digest('hex'), expectedDigest);
  return { firstBodyMs, elapsedMs, managedAllocatedBytes: after.allocatedBytes - before.allocatedBytes };
}

async function checkPausedClient(baseUrl, getStats, pid) {
  const beforePause = await getStats();
  const sample = startMemorySampler(pid);
  let response;
  try {
    response = await new Promise((resolve, reject) => {
      const request = get(new URL('/download', baseUrl), resolve);
      request.once('error', reject);
      request.setTimeout(5000, () => request.destroy(new Error('HTTP client timed out')));
    });
    assert.equal(response.statusCode, 200);
    if (response.readableLength === 0) await once(response, 'readable');
    response.pause();
    await delay(1000);
    assert.equal((await getStats()).active, 1, 'Transfer should remain active while the client is paused');
  } finally {
    response?.destroy();
    sample.stop();
  }
  const afterCancel = await waitForIdle(getStats);
  const memory = sample.result();
  assert.equal(afterCancel.cancelled, beforePause.cancelled + 1);
  if (readMode !== 'buffered')
    assert.ok(memory.peakRssBytes - memory.startRssBytes < bufferingGuard,
      'Paused client caused excessive server RSS growth');
  return { ...memory, pausedMs: 1000, cancelledRequests: afterCancel.cancelled - beforePause.cancelled };
}

function startMemorySampler(pid) {
  const readMemory = () => {
    const status = readFileSync(`/proc/${pid}/status`, 'utf8');
    const bytes = name => Number(status.match(new RegExp(`^${name}:\\s+(\\d+) kB$`, 'm'))?.[1]) * 1024;
    const rss = bytes('VmRSS');
    const highWater = bytes('VmHWM');
    const anonymous = bytes('RssAnon');
    const fileBacked = bytes('RssFile');
    assert.ok(rss > 0 && highWater > 0, 'Expected Linux process memory statistics');
    return { rss, highWater, anonymous, fileBacked };
  };
  const initial = readMemory();
  let peak = initial;
  let processHighWaterRssBytes = initial.highWater;
  let samples = 1;
  const sample = () => {
    const current = readMemory();
    if (current.rss > peak.rss) peak = current;
    processHighWaterRssBytes = current.highWater;
    samples++;
  };
  const timer = setInterval(sample, 10);
  return {
    stop() {
      clearInterval(timer);
      sample();
    },
    result: () => ({
      startRssBytes: initial.rss,
      peakRssBytes: peak.rss,
      anonymousRssIncreaseAtPeakBytes: peak.anonymous - initial.anonymous,
      fileBackedRssIncreaseAtPeakBytes: peak.fileBacked - initial.fileBacked,
      processHighWaterRssBytes,
      rssSamples: samples,
    }),
  };
}
