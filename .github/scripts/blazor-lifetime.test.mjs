import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test, { beforeEach, afterEach } from 'node:test';

const globalNames = ['document', 'window', 'navigator', 'ResizeObserver', 'Blazor', 'fetch'];
let savedGlobals;
beforeEach(() => {
    savedGlobals = new Map(globalNames.map((name) => [name, Object.getOwnPropertyDescriptor(globalThis, name)]));
});
afterEach(() => {
    for (const [name, descriptor] of savedGlobals) {
        if (descriptor) Object.defineProperty(globalThis, name, descriptor);
        else delete globalThis[name];
    }
});

const source = await readFile(new URL('../../twodog.blazor/wwwroot/2dog.blazor.js', import.meta.url), 'utf8');
let generation = 0;
const deferred = () => {
    let resolve;
    const promise = new Promise((r) => { resolve = r; });
    return { promise, resolve };
};

async function view(initFS = async () => {}) {
    const calls = [];
    globalThis.document = { baseURI: 'https://example.test/' };
    globalThis.window = { devicePixelRatio: 1 };
    globalThis.ResizeObserver = class {
        observe() { calls.push('observe'); }
        disconnect() { calls.push('disconnect'); }
    };
    globalThis.Blazor = { runtime: { Module: {
        initFS,
        copyToFS: () => calls.push('copy'),
        initConfig: () => calls.push('configure'),
    } } };
    const module = await import(`data:text/javascript,${encodeURIComponent(source)}#${generation++}`);
    const canvas = { tabIndex: -1, clientWidth: 640, clientHeight: 480 };
    const options = { packUrl: 'godot.pck', packName: 'godot.pck', resize: 0, locale: 'en' };
    return { ...module, canvas, options, calls };
}

test('WebGPU preparation requests adapter limits and reuses the device across lifetimes', async () => {
    const v = await view();
    let descriptor;
    let requests = 0;
    const device = { lost: new Promise(() => {}), destroy() { throw new Error('Device is still in use'); } };
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { gpu: {
        requestAdapter: async () => ({
            features: new Set(['float32-filterable']),
            limits: { maxStorageBuffersPerShaderStage: 16, maxBufferSize: 1000 },
            requestDevice: async value => { descriptor = value; requests++; return device; },
        }),
    } } });
    globalThis.fetch = async () => ({ ok: true, arrayBuffer: async () => new ArrayBuffer(0) });
    v.options.renderingDriver = 'webgpu';
    await v.prepare(v.canvas, v.options);
    v.release(v.canvas);
    await v.prepare(v.canvas, v.options);
    assert.equal(requests, 1);
    assert.equal(globalThis.Blazor.runtime.Module.preinitializedWebGPUDevice, device);
    assert.deepEqual(descriptor.requiredFeatures, ['float32-filterable']);
    assert.deepEqual(descriptor.requiredLimits, { maxStorageBuffersPerShaderStage: 16, maxBufferSize: 1000 });
});

test('WebGPU preparation falls back to OpenGL without a browser GPU', async () => {
    const v = await view();
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: {} });
    globalThis.fetch = async () => ({ ok: true, arrayBuffer: async () => new ArrayBuffer(0) });
    const warn = console.warn;
    const warnings = [];
    console.warn = (...values) => warnings.push(values.join(' '));
    try {
        v.options.renderingDriver = 'webgpu';
        assert.equal(await v.prepare(v.canvas, v.options), 'opengl3');
    } finally {
        console.warn = warn;
    }
    assert.match(warnings.join('\n'), /falling back to WebGL 2 Compatibility/);
    assert.equal(globalThis.Blazor.runtime.Module.preinitializedWebGPUDevice, undefined);
    assert.deepEqual(v.calls, ['copy', 'observe', 'configure']);
});

// A passing check keeps the device; a rejection or a synchronous throw falls back and destroys it.
for (const [name, check, expected] of [
    ['passes', async () => {}, 'webgpu'],
    ['rejects', async () => { throw new Error('WebGPU on this adapter failed the double-precision self-test'); }, 'opengl3'],
    ['throws', () => { throw new Error('WebGPU on this adapter failed the double-precision self-test'); }, 'opengl3'],
]) {
    test(`double-precision runtimes select ${expected} when the WebGPU self-test ${name}`, async () => {
        const v = await view();
        let destroyed = false;
        const device = { lost: new Promise(() => {}), destroy() { destroyed = true; } };
        globalThis.Blazor.runtime.Module.godotCheckDoublePrecision = value => {
            assert.equal(value, device);
            return check();
        };
        Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { gpu: {
            requestAdapter: async () => ({ features: new Set(), limits: {}, requestDevice: async () => device }),
        } } });
        globalThis.fetch = async () => ({ ok: true, arrayBuffer: async () => new ArrayBuffer(0) });
        const warn = console.warn;
        const warnings = [];
        console.warn = (...values) => warnings.push(values.join(' '));
        try {
            v.options.renderingDriver = 'webgpu';
            assert.equal(await v.prepare(v.canvas, v.options), expected);
        } finally {
            console.warn = warn;
        }
        const passed = expected === 'webgpu';
        assert.equal(destroyed, !passed);
        assert.equal(globalThis.Blazor.runtime.Module.preinitializedWebGPUDevice, passed ? device : undefined);
        if (!passed) assert.match(warnings.join(' '), /failed the double-precision self-test/);
    });
}

test('cancelling WebGPU preparation destroys the unclaimed device', async () => {
    const v = await view();
    const pending = deferred();
    let destroyed = false;
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { gpu: {
        requestAdapter: async () => ({ features: new Set(), limits: {}, requestDevice: () => pending.promise }),
    } } });
    v.options.renderingDriver = 'webgpu';
    const starting = v.prepare(v.canvas, v.options);
    v.release(v.canvas);
    pending.resolve({ destroy() { destroyed = true; } });
    await assert.rejects(starting, { name: 'AbortError' });
    assert.equal(destroyed, true);
    assert.equal(globalThis.Blazor.runtime.Module.preinitializedWebGPUDevice, undefined);
    assert.deepEqual(v.calls, []);
});

test('release during filesystem initialization prevents late fetch and canvas setup', async () => {
    const fs = deferred();
    const v = await view(() => fs.promise);
    globalThis.fetch = async () => { throw new Error('A cancelled view must not fetch'); };
    const starting = v.prepare(v.canvas, v.options);
    v.release(v.canvas);
    fs.resolve();
    await assert.rejects(starting, { name: 'AbortError' });
    assert.deepEqual(v.calls, []);
});

test('release while reading the pack prevents overwriting the next view runtime', async () => {
    const body = deferred();
    const reading = deferred();
    const v = await view();
    globalThis.fetch = async () => ({ ok: true, arrayBuffer() { reading.resolve(); return body.promise; } });
    const starting = v.prepare(v.canvas, v.options);
    await reading.promise;
    v.release(v.canvas);
    body.resolve(new ArrayBuffer(0));
    await assert.rejects(starting, { name: 'AbortError' });
    assert.deepEqual(v.calls, []);
});

test('successful lifetimes release their observers and configure a fresh canvas', async () => {
    const v = await view();
    globalThis.fetch = async () => ({ ok: true, arrayBuffer: async () => new ArrayBuffer(0) });
    await v.prepare(v.canvas, v.options);
    v.release(v.canvas);
    v.release(v.canvas);
    const nextCanvas = { tabIndex: -1, clientWidth: 800, clientHeight: 600 };
    await v.prepare(nextCanvas, v.options);
    v.release(nextCanvas);
    assert.deepEqual(v.calls, ['copy', 'observe', 'configure', 'disconnect', 'copy', 'observe', 'configure', 'disconnect']);
    assert.equal(nextCanvas.width, 800);
    assert.equal(nextCanvas.height, 600);
});

test('a replacement view joins filesystem initialization left behind by a cancelled view', async () => {
    const fs = deferred();
    let mounts = 0;
    const v = await view(() => { mounts++; return fs.promise; });
    globalThis.fetch = async () => ({ ok: true, arrayBuffer: async () => new ArrayBuffer(0) });
    const first = v.prepare(v.canvas, v.options);
    const cancelled = assert.rejects(first, { name: 'AbortError' });
    v.release(v.canvas);
    const nextCanvas = { tabIndex: -1, clientWidth: 800, clientHeight: 600 };
    const next = v.prepare(nextCanvas, v.options);
    fs.resolve();
    await Promise.all([cancelled, next]);
    assert.equal(mounts, 1);
    assert.deepEqual(v.calls, ['copy', 'observe', 'configure']);
    v.release(nextCanvas);
});

test('a transient network failure of the pack download is retried', async () => {
    const v = await view();
    let attempts = 0;
    globalThis.fetch = async () => {
        if (++attempts === 1) throw new TypeError('Failed to fetch');
        return { ok: true, arrayBuffer: async () => new ArrayBuffer(0) };
    };
    await v.prepare(v.canvas, v.options);
    assert.equal(attempts, 2);
    assert.deepEqual(v.calls, ['copy', 'observe', 'configure']);
    v.release(v.canvas);
});

test('a missing pack fails without retrying', async () => {
    const v = await view();
    let attempts = 0;
    globalThis.fetch = async () => { attempts++; return { ok: false, status: 404 }; };
    await assert.rejects(v.prepare(v.canvas, v.options), /HTTP 404/);
    assert.equal(attempts, 1);
    assert.deepEqual(v.calls, []);
});

test('release while waiting to retry the pack stops further attempts', async () => {
    const v = await view();
    let attempts = 0;
    const failed = deferred();
    globalThis.fetch = async () => { attempts++; failed.resolve(); throw new TypeError('Failed to fetch'); };
    const starting = v.prepare(v.canvas, v.options);
    await failed.promise;
    v.release(v.canvas);
    await assert.rejects(starting, { name: 'AbortError' });
    assert.equal(attempts, 1);
    assert.deepEqual(v.calls, []);
});
