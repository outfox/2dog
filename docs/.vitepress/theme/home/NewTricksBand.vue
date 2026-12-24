<!-- New capabilities as a picker beside one detail panel: the list names every trick, the panel shows the
     picked one's schematic, how to turn it on, where it works and what it costs.
     Narrow screens show the same list as an accordion. Adding a trick is one entry here and one diagram in
     TrickDiagram.vue.

     The picker is a radio group and the panels follow it through :has(), so it needs no script and the
     arrow keys work. shortcut: browsers without :has() (before 2024) show no panel, add a v-show fallback
     if they ever matter. -->
<script setup lang="ts">
import { ref } from 'vue'
import { withBase } from 'vitepress'
import { iconUrl } from './icons'
import { copyToClipboard, unwrapShell } from '../shell-copy.mts'
import TrickDiagram, { type Diagram } from './TrickDiagram.vue'

// `file` captions the snippet in `code`; tricks without a snippet explain the setup in `how`.
type Trick = {
  id: Diagram
  title: string
  summary: string
  text: string
  // Rounded median speed ratios from three Windows x64 Release runs of Runner bench.
  speed?: { math: number; vector: number; position: number }
  tag?: string
  file?: string
  code?: string
  how?: string
  on: string[]
  demos?: { title: string; href: string }[]
  noteLabel?: string
  note: string
  more: string
  href: string
}

const webDemos = [
  { title: 'Tesseract Demo', href: 'http://tigerblue.itch.io/tesseract' },
  { title: 'Firedrake Pinball', href: 'http://tigerblue.itch.io/firedrake' },
  { title: 'grau.exe', href: 'http://tigerblue.itch.io/grau' },
]

// Groups wear the Hosts band's hues: teal for web, lime for desktop; Godot's own sky marks the engine and
// .NET violet the editor's C# tricks.
const groups: { label: string; icon: string; hue: string; tricks: Trick[] }[] = [
  {
    label: 'Web',
    icon: 'globe',
    hue: 'var(--hue-teal)',
    tricks: [
      {
        id: 'web-csharp',
        title: 'Godot C# in the browser!',
        summary: 'Publish your C# game as a static site.',
        text: 'Godot and your C# scripts run in the browser with WebAssembly. From the folder containing <code>project.godot</code>, add a Web host and publish it. Replace <code>MyGame.web</code> with the host folder name.',
        file: 'Terminal',
        code: '<span class="f">dnx</span> 2dog add <span class="t">--web</span>\n<span class="f">dotnet</span> publish MyGame.web',
        on: ['Browser'],
        demos: webDemos,
        note: 'Install <code>wasm-tools</code> if prompted. Upload the contents of <code>dist/MyGame.web/</code> to your web host. If you use GDExtensions, build them for WebAssembly.',
        more: 'Set up the Web host',
        href: '/getting-started',
      },
      {
        id: 'webgpu',
        title: 'WebGPU driver',
        summary: 'Forward+ and Mobile in the browser.',
        text: "Set the web renderer in <code>project.godot</code> to try Forward+ without changing your desktop settings. For Mobile, use <code>mobile</code>. Bake shaders before publishing to shorten the first load.",
        tag: 'Experimental',
        file: 'project.godot',
        code: '[<span class="t">rendering</span>]\n\n<span class="f">renderer/rendering_method.web</span>=<span class="s">"forward_plus"</span>',
        on: ['Browser', 'Windows', 'Linux', 'macOS'],
        demos: webDemos,
        noteLabel: 'Experimental?',
        note: `<p><a href="https://github.com/gpuweb/gpuweb/wiki/Implementation-Status" target="_blank" rel="noopener noreferrer">WebGPU Browser Implementation Status</a></p>
          <p>If the browser cannot start WebGPU, the game falls back to Compatibility. Check your lighting and effects in both renderers.</p>`,
        more: 'Set up WebGPU',
        href: '/configuration/new-tricks/webgpu',
      },
      {
        id: 'wasm-threads',
        title: 'Multithreaded WebAssembly',
        summary: '.NET and Godot on worker threads.',
        text: "If your game uses <code>System.Threading</code> or Godot's <code>WorkerThreadPool</code>, enable threads in the Web host. The browser runs <code>Main</code> and the game loop on a worker.",
        tag: 'Experimental',
        file: 'MyGame.web.csproj',
        code: '&lt;<span class="t">WasmEnableThreads</span>&gt;<span class="k">true</span>&lt;/<span class="t">WasmEnableThreads</span>&gt;',
        on: ['Browser'],
        noteLabel: 'Experimental?',
        note: `<p>Your server must send the COOP and COEP headers for cross-origin isolation. Use a single thread for WebXR.</p>
          <p>On .NET 11, use the Mono runtime for threads. The WebAssembly CoreCLR runtime is single-threaded.</p>`,
        more: 'Set up threads on the web',
        href: '/hosts/web#multithreading',
      },
    ],
  },
  {
    label: 'Editor',
    icon: 'EditorInspector',
    hue: 'var(--id-dotnet)',
    tricks: [
      {
        id: 'inspector-docs',
        title: 'C# docs in the Inspector',
        summary: 'Tooltips and help pages for your C# exports.',
        text: "Put an XML summary above <code>[Export]</code> in your script. Open the 2dog Editor host, click <b>Build</b> and hover over the property in the Inspector. Press <b>F1</b> to find the script in Search Help.",
        file: 'Terminal',
        code: '<span class="f">dnx</span> 2dog add <span class="t">--editor</span>\n<span class="f">dotnet</span> run <span class="t">--project</span> MyGame.editor',
        on: ['Windows', 'Linux', 'macOS'],
        note: 'Use <code>[Description]</code> to override the summary. The official editor does not show these C# descriptions. Release builds omit them.',
        more: 'Document your exports',
        href: '/configuration/new-tricks/inspector-docs',
      },
      {
        id: 'hot-reload',
        title: 'C# script hot reloading',
        summary: 'Update C# scripts while the editor or game runs.',
        text: 'Open the 2dog Editor host to start <code>dotnet watch</code> automatically. Save a C# method edit to update <code>[Tool]</code> scripts in the editor or a game started with <b>Play</b> without restarting. For edits outside a method body, such as a new <code>[Export]</code>, the editor rebuilds and reloads the game assembly.',
        tag: 'Experimental',
        file: 'Terminal',
        code: '<span class="f">dnx</span> 2dog add <span class="t">--editor</span>\n<span class="f">dotnet</span> run <span class="t">--project</span> MyGame.editor',
        on: ['Windows', 'Linux', 'macOS'],
        note: `<p>In-place updates are experimental, and <b>Play</b> updates rely on the .NET SDK's internal update cache. After a full rebuild in the editor, stop and play again to load the new build.</p>
          <p>Pass <code>--build-on-save</code> for background builds alone, or <code>--no-hot-reload</code> to use the <b>Build</b> button. Under a debugger or Rider's Hot Reload agent, the host skips <code>dotnet watch</code>.</p>`,
        more: 'Configure reload options',
        href: '/configuration/editor#reload-options',
      },
      {
        id: 'gdscript-il',
        title: 'GDScript to .NET IL',
        summary: 'JIT+AOT compile GDScript and call it from C#.',
        speed: { math: 28, vector: 37, position: 1.9 },
        text: 'MSBuild compiles supported <code>.gd</code> files into a .NET assembly and generates typed C# interfaces. Godot still runs <code>@tool</code> scripts and any scripts the compiler skips. IL compilation is off by default. Enable it per host and rebuild.',
        tag: 'Experimental',
        file: 'Terminal',
        code: '<span class="f">dnx</span> 2dog configure MyGame.2dog <span class="t">--gdscript</span> il',
        on: ['Desktop', 'Web', 'Android', 'iOS'],
        noteLabel: 'Turn it off',
        note: 'Run the command again with <code>--gdscript native</code> and rebuild. This also removes access to the generated C# interfaces.',
        more: 'Choose how to run GDScript',
        href: '/cli/configure#choose-how-to-run-gdscript',
      },
    ],
  },
  {
    label: 'Engine',
    icon: 'cog',
    hue: 'var(--id-godot)',
    tricks: [
      {
        id: 'agile-flushing',
        title: 'Agile event flushing',
        summary: 'Check input between physics ticks.',
        text: "If a player presses jump between two physics ticks in one frame, the game can respond on the second tick. 2dog also checks for input before <code>_process</code>.",
        file: 'project.godot',
        code: '[<span class="t">input_devices</span>]\n\n<span class="f">buffering/agile_event_flushing</span>=<span class="k">true</span>',
        on: ['Windows', 'Linux', 'macOS', 'Android', 'iOS', 'Browser'],
        note: 'On iOS and in browsers, only gamepad input can arrive between ticks. Touch events arrive between frames.',
        more: 'Configure agile event flushing',
        href: '/configuration/new-tricks/agile-event-flushing',
      },
      {
        id: 'double',
        title: 'Double precision',
        summary: '64-bit floats for bigger worlds.',
        text: 'If objects jitter far from the origin, try the double-precision engine. It uses 64-bit floats for vectors and transforms.',
        file: 'Terminal',
        code: '<span class="f">dnx</span> 2dog add <span class="t">--double-precision</span>',
        on: ['Windows', 'Linux', 'macOS', 'Browser'],
        note: 'The switch covers the game and all of its hosts. GDExtensions and the Godot editor must be built for double precision as well.',
        more: 'Switch to double precision',
        href: '/build-variants#double-precision',
      },
      {
        id: 'instances',
        title: 'Multiple instances',
        summary: 'Several isolated engines in one process.',
        text: 'Run two games side by side with separate scene trees. Each engine needs its own <code>AssemblyLoadContext</code>.',
        tag: 'Experimental',
        how: 'Build the <code>twodog.hosting</code> projects from the repository. They are not on NuGet yet.',
        on: ['Windows', 'Linux'],
        note: `<p>Each engine loads its own copy of the native <code>libgodot</code> library. The working directory, environment variables and process-wide signal handlers stay shared.</p>
          <p>"Signal handlers" above means POSIX signal handlers on Linux and OS or C runtime handlers on Windows. Godot signal connections belong to individual objects as usual.</p>`,
        more: 'Read about concurrent engines',
        href: '/known-issues/single-instance#concurrent-engines',
      },
    ],
  },
  {
    label: 'Desktop',
    icon: 'desktop',
    hue: 'var(--hue-lime)',
    tricks: [
      {
        id: 'uri',
        title: 'Custom URI schemes',
        summary: 'Open your game from a link.',
        text: 'Register <code>mygame</code> to open your game from a link like <code>mygame://level/2</code>. Subscribe before startup. Validate the destination and queue scene changes for the game thread.',
        file: 'Program.cs',
        code: 'twodog.<span class="t">Engine</span>.UriOpened += uri =&gt; Console.<span class="f">WriteLine</span>(uri.OriginalString);\n<span class="k">if</span> (!twodog.<span class="t">Engine</span>.<span class="f">PrepareUriStartup</span>(<span class="s">"mygame"</span>, <span class="k">ref</span> args))\n    <span class="k">return</span>;',
        on: ['Windows', 'Linux'],
        noteLabel: 'OS specifics',
        note: `<p>By default, the running game receives the link over a per-user named pipe.</p>
          <p>Pass <code>UriActivationMode.<wbr>NewInstance</code> to open a new process.</p>
          <p>Windows registers URI schemes per user without elevation. Linux uses a <a href="https://specifications.freedesktop.org" target="_blank" rel="noopener noreferrer">desktop entry</a>.</p>`,
        more: 'Register a URI scheme',
        href: '/configuration/new-tricks/uri-schemas',
      },
      {
        id: 'zero-copy',
        title: 'Zero-copy rendering',
        summary: 'Frames go straight into your UI, on the GPU.',
        text: 'Godot and your UI framework share one GPU texture, so a frame never passes through the CPU. Your own controls draw on top of the running game.',
        how: 'On by default. <code>PresentationMode</code> starts as <code>Auto</code>, which shares the texture where the graphics backend allows it.',
        on: ['Avalonia', 'Qt Quick on Windows', 'MAUI on Windows'],
        note: `<p>Set the mode to <code>Gpu</code> to require sharing.</p>
          <p>In <code>Auto</code> mode the host can copy frames through the CPU if sharing fails.</p>`,
        more: 'See how hosts present frames',
        href: '/hosts/qt#rendering-and-lifecycle',
      },
      {
        id: 'readback',
        title: 'CPU frame readback',
        summary: 'Show frames without GPU texture sharing.',
        text: "When Godot and your UI cannot share a GPU texture, the host copies each frame through the CPU. You can still draw controls over the game.",
        file: 'Program.cs',
        code: '<span class="k">using var</span> session = <span class="k">new</span> <span class="t">QtGodotSession</span>(<span class="s">"MyGame"</span>, args: args)\n{\n    PresentationMode = <span class="t">QtPresentationMode</span>.Cpu,\n};',
        on: ['Avalonia', 'Qt Quick', 'MAUI on Windows'],
        note: 'Leave the mode on <code>Auto</code> unless you want to force CPU copies. Copying large frames can lower the frame rate.',
        more: 'See the session properties',
        href: '/configuration/qt#session-properties',
      },
      {
        id: 'window-visibility',
        title: 'Hidden window & no taskbar',
        summary: 'Hide the window or its taskbar button.',
        text: 'For off-screen rendering tests, pass <code>--hidden-window</code> to keep the GPU active without showing a window. To keep an overlay visible without a taskbar button or Dock icon, use <code>--no-taskbar</code>.',
        file: 'Program.cs',
        code: '<span class="k">using var</span> engine = <span class="k">new</span> <span class="t">Engine</span>(\n    <span class="s">"MyGame"</span>,\n    args: [<span class="s">"--hidden-window"</span>]);',
        on: ['Windows', 'Linux (X11)', 'macOS'],
        note: 'Rendering fixtures pass <code>--no-taskbar</code> by default. Avalonia and Qt hosts already pass <code>--hidden-window</code>.',
        more: 'Read about Hidden Window',
        href: '/configuration/new-tricks/hidden-window',
      },
      {
        id: 'single-file',
        title: 'Single-file publish',
        summary: 'Bundle the engine and game in one executable.',
        text: 'This Windows build includes the .NET runtime, C# code, game pack and native libraries. Ship the <code>licenses/</code> folder and any GDExtension data files beside the executable.',
        file: 'Terminal',
        code: '<span class="f">dotnet</span> publish MyGame.2dog <span class="t">-c</span> Release <span class="t">-r</span> win-x64 \\\n  <span class="t">-p:PublishSingleFile</span>=<span class="k">true</span> <span class="t">-p:TwoDogEmbedPack</span>=<span class="k">true</span> \\\n  <span class="t">-p:IncludeNativeLibrariesForSelfExtract</span>=<span class="k">true</span>',
        on: ['Desktop', 'Avalonia', 'WinForms', 'WinUI 3'],
        note: 'With the last switch, .NET unpacks the engine libraries on first start, about 110 MB on Windows. macOS publishes an app bundle.',
        more: 'Publish a single file',
        href: '/configuration#single-file',
      },
    ],
  },
]

// The detail panel spans one row per group heading and trick.
const rows = groups.reduce((n, g) => n + 1 + g.tricks.length, 0)

// In the accordion, the panel that closes above the picked row would push that row out of view.
const reveal = (e: Event) => (e.target as HTMLElement).closest('.trick-pick')!.scrollIntoView({ block: 'nearest' })

const copiedId = ref<Diagram | null>(null)
let copyTimer: number | undefined

async function copyTrick(trick: Trick, e: MouseEvent) {
  const raw = (e.currentTarget as HTMLElement).closest('dd')?.querySelector('.trick-code')?.textContent ?? ''
  const text = trick.file === 'Terminal' ? unwrapShell(raw) : raw.trim()
  if (!(await copyToClipboard(text))) return
  copiedId.value = trick.id
  window.clearTimeout(copyTimer)
  copyTimer = window.setTimeout(() => {
    copiedId.value = null
  }, 2000)
}
</script>

<template>
  <section class="home-section tricks" id="new-tricks" aria-labelledby="new-tricks-title">
    <div class="home-wrap">
      <div class="hosts-head">
        <div>
          <p class="home-kicker">
            <span class="gd-icon" :style="{ '--gd-icon': iconUrl('magic_wand') }" aria-hidden="true"></span>WHO'S A GOOD GODOT?
          </p>
          <h2 id="new-tricks-title" class="home-h2">New Tricks<a class="home-anchor" href="#new-tricks" aria-label="Permalink to this section">#</a></h2>
          <p class="home-intro">
            <strong>2dog</strong> offers a variety of optional features on top of Godot. They add popular capabilities and optimizations, and stay compatible with core Godot.
          </p>
        </div>
        <a class="hosts-more" :href="withBase('/configuration/new-tricks/')">What's the catch? <span aria-hidden="true">→</span></a>
      </div>

      <div class="tricks-board" role="radiogroup" aria-label="Pick a trick to see its details" :style="{ '--rows': rows }">
        <template v-for="(g, gi) in groups" :key="g.label">
          <h3 class="tricks-group" :style="{ '--mark': g.hue }">
            <span class="gd-icon" :style="{ '--gd-icon': iconUrl(g.icon) }" aria-hidden="true"></span>{{ g.label }}
          </h3>
          <div v-for="(t, ti) in g.tricks" :key="t.id" class="trick" :style="{ '--mark': g.hue }">
            <label class="trick-pick">
              <input class="trick-radio" type="radio" name="trick" :value="t.id" :checked="gi + ti === 0" @change="reveal" />
              <span class="trick-name">{{ t.title }}<span v-if="t.tag" class="host-tag">{{ t.tag }}</span></span>
              <span class="trick-summary">{{ t.summary }}</span>
            </label>
            <div class="trick-detail">
              <div class="trick-fig"><TrickDiagram :name="t.id" /></div>
              <div class="trick-body">
                <p class="trick-text" v-html="t.text"></p>
                <dl class="trick-facts">
                  <template v-if="t.speed">
                    <dt>Loop speed</dt>
                    <dd>
                      Approximate speed vs. the GDScript interpreter (1×)
                      <ul class="trick-speed">
                        <li><strong>{{ t.speed.math }}×</strong> Typed math</li>
                        <li><strong>{{ t.speed.vector }}×</strong> Vector2 math</li>
                        <li><strong>{{ t.speed.position }}×</strong> Node2D.position</li>
                      </ul>
                      We timed <a href="https://github.com/outfox/2dog/tree/HEAD/tests/gdscript-compiler/game/bench.gd">individual loops</a>
                      on Windows x64 in Release mode.
                    </dd>
                  </template>
                  <dt>Turn it on</dt>
                  <dd>
                    <template v-if="t.code">
                      <span class="trick-file">{{ t.file }}</span>
                      <div class="trick-code-wrap">
                        <button
                          type="button"
                          class="home-copy"
                          :class="{ copied: copiedId === t.id }"
                          title="Copy code"
                          data-copied="Copied"
                          :aria-label="`Copy ${t.title} snippet`"
                          @click="copyTrick(t, $event)"
                        ></button>
                        <pre class="trick-code" tabindex="0" :aria-label="`${t.title}: ${t.file}`"><code v-html="t.code"></code></pre>
                      </div>
                      <span class="visually-hidden" aria-live="polite">{{ copiedId === t.id ? 'Snippet copied' : '' }}</span>
                    </template>
                    <span v-else v-html="t.how"></span>
                  </dd>
                  <dt>Works on</dt>
                  <dd>
                    <ul class="trick-on">
                      <li v-for="o in t.on" :key="o">{{ o }}</li>
                    </ul>
                  </dd>
                  <template v-if="t.demos">
                    <dt>Demos</dt>
                    <dd>
                      <ul class="trick-demos">
                        <li v-for="demo in t.demos" :key="demo.href">
                          <a :href="demo.href" target="_blank" rel="noopener noreferrer">{{ demo.title }}</a>
                        </li>
                      </ul>
                    </dd>
                  </template>
                  <dt>{{ t.noteLabel ?? 'Keep in mind' }}</dt>
                  <dd v-html="t.note"></dd>
                </dl>
                <a class="hosts-more" :href="withBase(t.href)">{{ t.more }} <span aria-hidden="true">→</span></a>
              </div>
            </div>
          </div>
        </template>
      </div>
    </div>
  </section>
</template>

<style>
.tricks {
  background:
    linear-gradient(var(--ed-grid) 1px, transparent 1px),
    linear-gradient(90deg, var(--ed-grid) 1px, transparent 1px),
    var(--ed-dark-2);
  background-size: 32px 32px, 32px 32px, auto;
}

/* ---------- Picker ---------- */

.tricks-group {
  display: flex;
  align-items: center;
  gap: 10px;
  margin: 16px 0 4px;
  padding: 0 14px;
  font-size: 15px;
  font-weight: 700;
  color: var(--ed-text-2);
}

.tricks-group:first-child {
  margin-top: 0;
}

.tricks-group .gd-icon {
  width: 16px;
  height: 16px;
  background-color: var(--mark);
}

.trick-pick {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: 2px;
  margin: 0;
  padding: 8px 14px;
  border: 1px solid transparent;
  border-radius: 10px;
  /* Keeps the fixed nav off a row that reveal() scrolls to. */
  scroll-margin-top: calc(var(--vp-nav-height) + 12px);
  cursor: pointer;
  transition: background-color 0.12s ease-out, border-color 0.12s ease-out;
}

/* The radio stays focusable for the keyboard; its row shows the state. */
.trick-radio {
  position: absolute;
  opacity: 0;
  pointer-events: none;
}

.trick-pick:hover {
  background: color-mix(in srgb, var(--ed-base) 60%, transparent);
}

.trick-pick:has(:checked) {
  border-color: color-mix(in srgb, var(--mark) 45%, var(--ed-seam));
  background: var(--ed-base);
  box-shadow: inset 3px 0 0 var(--mark);
}

.trick-pick:has(:focus-visible) {
  outline: 2px solid var(--ed-accent);
  outline-offset: 2px;
}

.trick-name {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  font-size: 17px;
  font-weight: 700;
  color: var(--ed-text-1);
}

.trick-summary {
  font-size: 15px;
  line-height: 1.45;
  color: var(--ed-text-2);
}

/* ---------- Detail panel ---------- */

.trick-detail {
  --trick-panel: var(--ed-dark-1);
  display: none;
  flex-direction: column;
  min-width: 0;
  margin: 6px 0 12px;
  overflow: hidden;
  border: 1px solid var(--ed-seam);
  border-radius: 12px;
  background: var(--ed-base);
}

.trick-pick:has(:checked) + .trick-detail {
  display: flex;
}

.trick-fig {
  display: grid;
  grid-template-columns: minmax(0, 1fr);
  place-items: center;
  padding: clamp(16px, 3vw, 36px) clamp(6px, 2vw, 24px);
  border-bottom: 1px solid var(--ed-seam);
  background:
    radial-gradient(ellipse, var(--trick-panel), transparent 80%),
    linear-gradient(var(--ed-grid) 1px, transparent 1px),
    linear-gradient(90deg, var(--ed-grid) 1px, transparent 1px),
    var(--trick-panel);
  background-size: auto, 20px 20px, 20px 20px, auto;
  background-position: center;
}

.trick-fig .trick-svg {
  /* At 4:3 scale the labels match the 17px body and 15px inline code. */
  width: min(100%, 384px);
  height: auto;
}

.trick-body {
  display: flex;
  flex: 1;
  flex-direction: column;
  padding: 20px min(5vw, 20px);
}

.trick-text {
  max-width: 62ch;
  margin: 0;
  color: var(--ed-text-1);
}

/* Move a token to the next line intact. Only split it if it exceeds the whole column. */
.trick-body :not(pre) > code {
  display: inline-block;
  width: max-content;
  max-width: 100%;
  overflow-wrap: anywhere;
  line-height: 1.35;
}

/* Facts read like inspector rows: the property on the left, its value on the right. */
.trick-facts {
  display: grid;
  grid-template-columns: minmax(0, 1fr);
  margin: 20px 0;
  font-size: 15px;
  line-height: 1.5;
}

.trick-facts dt {
  padding-top: 12px;
  border-top: 1px solid var(--ed-seam);
  font-weight: 600;
  color: var(--ed-text-2);
}

.trick-facts dd {
  min-width: 0;
  margin: 0;
  padding: 4px 0 12px;
  color: var(--ed-text-2);
}

.trick-facts dd p {
  margin: 0;
}

.trick-facts dd p + p {
  margin-top: 0.6em;
}

.trick-speed {
  display: flex;
  flex-wrap: wrap;
  gap: 8px 24px;
  margin: 10px 0;
  padding: 0;
  list-style: none;
}

.trick-speed strong {
  display: block;
  font-size: 1.5rem;
  line-height: 1.2;
  color: var(--mark);
}

.trick-demos {
  margin: 0;
  padding-left: 1.25em;
  list-style: disc;
}

.trick-facts a {
  color: var(--ed-accent);
  font-weight: 600;
}

.trick-facts a:hover {
  text-decoration: underline;
}

.trick-file {
  display: block;
  margin-bottom: 6px;
  font-family: var(--vp-font-family-mono), monospace;
  font-size: 12px;
  color: var(--ed-text-3);
}

.trick-code-wrap {
  position: relative;
}

.trick-code-wrap > .home-copy {
  position: absolute;
  top: 6px;
  inset-inline-end: 6px;
  z-index: 2;
  opacity: 0;
}

.trick-code-wrap:hover > .home-copy,
.trick-code-wrap > .home-copy:focus-visible,
.trick-code-wrap > .home-copy.copied {
  opacity: 1;
}

@media (hover: none) {
  .trick-code-wrap > .home-copy {
    opacity: 1;
  }
}

.trick-code {
  margin: 0;
  padding: 14px 16px;
  overflow-x: auto;
  border: 1px solid var(--ed-seam);
  border-radius: 8px;
  background: var(--code-bg);
  font-family: var(--vp-font-family-mono), monospace;
  font-size: 13px;
  line-height: 1.6;
  color: var(--ed-text-1);
}

.trick-on {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin: 0;
  padding: 0;
  list-style: none;
}

.trick-on li {
  padding: 1px 10px;
  border: 1px solid var(--ed-seam);
  border-radius: 999px;
  font-size: 13px;
  font-weight: 600;
  color: var(--ed-text-1);
}

.trick-body .hosts-more {
  align-self: flex-start;
  margin-top: auto;
}

/* ---------- Narrow: an accordion, so each row shows that it opens ---------- */

@media (max-width: 1023px) {
  .trick-pick {
    padding-right: 44px;
  }

  .trick-pick::after {
    content: '';
    position: absolute;
    top: 50%;
    right: 18px;
    width: 8px;
    height: 8px;
    margin-top: -6px;
    border: solid var(--ed-text-3);
    border-width: 0 2px 2px 0;
    transform: rotate(45deg);
  }

  .trick-pick:has(:checked)::after {
    margin-top: -2px;
    border-color: var(--mark);
    transform: rotate(-135deg);
  }
}

/* ---------- Wide: the list on the left, the picked panel beside it ---------- */

@media (min-width: 1024px) {
  /* The last, flexible row takes up a panel taller than the list, so the list rows keep their height. */
  .tricks-board {
    display: grid;
    grid-template-columns: 352px minmax(0, 1fr);
    grid-template-rows: repeat(var(--rows), auto) 1fr;
    column-gap: 24px;
  }

  .trick {
    display: contents;
  }

  .tricks-group,
  .trick-pick {
    grid-column: 1;
  }

  .trick-pick {
    margin-top: 2px;
  }

  .trick-detail {
    grid-column: 2;
    grid-row: 1 / -1;
    margin: 0;
  }

  .trick-body {
    padding: 24px 32px;
  }

  .trick-facts {
    grid-template-columns: 136px minmax(0, 1fr);
  }

  .trick-facts dt,
  .trick-facts dd {
    padding: 12px 0;
    border-top: 1px solid var(--ed-seam);
  }
}

/* ---------- Motion: the picked trick's 2dog paths and scene outlines move ---------- */

.trick-pick:has(:checked) + .trick-detail .flow {
  stroke-dasharray: 4 4;
  animation: trick-flow 0.6s linear infinite;
}

@keyframes trick-flow {
  to {
    stroke-dashoffset: -8;
  }
}

/* Each instance's scene turns a moment after the previous one, then rests; the circle flips edge-on like a coin. */
.trick-pick:has(:checked) + .trick-detail .spin {
  animation: trick-spin 2s cubic-bezier(0.65, 0, 0.35, 1) var(--delay, 0s) infinite;
}

.trick-pick:has(:checked) + .trick-detail .flip {
  animation: trick-flip 2s var(--delay, 0s) infinite;
}

.trick-pick:has(:checked) + .trick-detail .grow {
  animation: trick-grow 3s ease-in-out infinite;
}

.trick-pick:has(:checked) + .trick-detail .hop {
  animation: trick-hop 3s ease-in-out infinite;
}

@keyframes trick-hop {
  0%, 24%, 100% { transform: translateY(0); }
  12% { transform: translateY(-5px); }
}

@keyframes trick-grow {
  50% {
    transform: scale(1.05);
  }
}

@keyframes trick-spin {
  50%,
  100% {
    transform: rotate(var(--turn));
  }
}

@keyframes trick-flip {
  0% {
    animation-timing-function: cubic-bezier(0.55, 0, 1, 0.45);
  }
  25% {
    transform: scaleX(0.08);
    animation-timing-function: cubic-bezier(0, 0.55, 0.45, 1);
  }
  50%,
  100% {
    transform: scaleX(1);
  }
}

@media (prefers-reduced-motion: reduce) {
  .trick-detail .flow,
  .trick-detail .spin,
  .trick-detail .flip,
  .trick-detail .hop,
  .trick-detail .grow {
    animation: none !important;
  }
}
</style>
