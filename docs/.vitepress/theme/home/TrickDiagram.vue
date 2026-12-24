<!-- Sky marks Godot, violet .NET, lime the feature being demonstrated and amber the game scene. -->
<script lang="ts">
export type Diagram =
  | 'uri'
  | 'web-csharp'
  | 'webgpu'
  | 'instances'
  | 'double'
  | 'gdscript-il'
  | 'agile-flushing'
  | 'wasm-threads'
  | 'zero-copy'
  | 'single-file'
  | 'readback'
  | 'window-visibility'
  | 'inspector-docs'
  | 'hot-reload'

const browsers = ['Chromium', 'Webkit', 'QtWebEngine', 'Vivaldi', 'Firefox']

// The parts a single-file publish folds in, in their owners' colors.
const singleFiles = [
  { label: 'libgodot', tone: 'c-godot' },
  { label: 'Game.pck', tone: 'c-godot' },
  { label: 'Game.dll', tone: 'c-net' },
  { label: 'ext.dll', tone: 'c-mute' },
]
</script>

<script setup lang="ts">
import { computed } from 'vue'
import { useData, withBase } from 'vitepress'

defineProps<{ name: Diagram }>()

const { isDark } = useData()
const dogIcon = computed(() => withBase(isDark.value ? '/icon.svg' : '/icon-light.svg'))
</script>

<template>
  <svg class="trick-svg" viewBox="0 0 288 144" width="288" height="144" aria-hidden="true">
    <template v-if="name === 'web-csharp'">
      <g class="c-godot">
        <rect class="f" x="4" y="24" width="72" height="34" rx="7" />
        <image :href="withBase('/icons/godot-editor/Godot.svg')" x="11" y="31" width="20" height="20" />
        <text x="36" y="46">Godot</text>
      </g>
      <g class="c-net">
        <rect class="f" x="4" y="86" width="72" height="34" rx="7" />
        <path class="s" d="M22 99 l-4 4 4 4 M33 99 l4 4 -4 4 M30 96 l-5 14" />
        <text x="45" y="108">C#</text>
      </g>
      <g class="c-hot">
        <path class="s" d="M35 72 h10 M40 67 v10" />
        <path class="s flow" d="M56 72 H100" />
        <path class="s" d="M95 67 l5 5 -5 5" />
      </g>
      <g class="c-mute">
        <rect class="f" x="108" y="9" width="176" height="126" rx="8" />
        <circle v-for="x in [120, 128, 136]" :key="x" class="d" :cx="x" cy="22" r="2" />
        <rect class="s fine" x="147" y="14" width="128" height="16" rx="8" />
        <text class="mono ink" x="211" y="26" text-anchor="middle">localhost</text>
        <path class="s fine" d="M108 35 H284" />
      </g>
      <g class="c-godot">
        <rect v-for="i in [0, 1, 2]" :key="i" class="f" :x="118 + 56 * i" :y="112 - 17 * i" width="44" height="9" rx="3" />
      </g>
      <g class="hop">
        <image :href="dogIcon" x="123" y="77" width="34" height="34" />
      </g>
      <g class="c-scene">
        <g v-for="(y, i) in [70, 60, 70]" :key="i" :transform="`translate(${173 + 22 * i} ${y})`">
          <ellipse class="flip d" rx="5" ry="7" :style="{ '--delay': `${i * 0.15}s` }" />
        </g>
      </g>
      <g class="c-hot">
        <path class="s" d="M247 78 V47" />
        <path class="d" d="M247 47 l19 7 -19 7 Z" />
      </g>
    </template>

    <template v-else-if="name === 'inspector-docs'">
      <g class="c-net">
        <rect class="f" x="3" y="20" width="124" height="96" rx="7" />
        <text x="12" y="39">Player.cs</text>
        <path class="s fine" d="M3 47 H127" />
        <text class="mono c-hot" x="12" y="66">/// Glow radius.</text>
        <text class="mono" x="12" y="85">[Export]</text>
        <text class="mono ink" x="12" y="102">float Radius;</text>
      </g>
      <g class="c-hot">
        <path class="s flow" d="M132 74 H146" />
        <path class="s" d="M142 70 l4 4 -4 4" />
      </g>
      <g class="c-mute">
        <rect class="f" x="151" y="10" width="106" height="96" rx="7" />
        <text class="ink" x="160" y="29">Inspector</text>
        <path class="s fine" d="M151 37 H257" />
        <text x="160" y="56">Color</text>
        <rect class="d c-scene" x="218" y="44" width="31" height="15" rx="3" />
        <text x="160" y="78">Radius</text>
        <rect class="f" x="218" y="65" width="31" height="18" rx="4" />
        <text class="mono" x="224" y="78">2.5</text>
      </g>
      <g class="c-hot">
        <path class="d" d="M204 74 V88 l4 -4 3 6 3 -1.5 -3 -6 h6 Z" />
        <rect class="f tooltip" x="198" y="92" width="87" height="40" rx="5" />
        <text x="206" y="108">Radius</text>
        <text class="ink regular" x="206" y="124">Glow radius.</text>
      </g>
    </template>

    <template v-else-if="name === 'hot-reload'">
      <g class="c-net">
        <rect class="f" x="4" y="24" width="112" height="96" rx="7" />
        <text x="14" y="43">Player.cs</text>
        <path class="s fine" d="M4 51 H116" />
        <text class="mono ink" x="14" y="70">void Jump() {</text>
        <path class="s c-hot" d="M12 79 v13" />
        <text class="mono c-hot" x="20" y="89">vel.Y = -9;</text>
        <text class="mono ink" x="14" y="108">}</text>
      </g>
      <g class="c-hot">
        <text class="small" x="134" y="63" text-anchor="middle">Save</text>
        <path class="s flow" d="M121 72 H148 C160 72 158 38 172 38 M148 72 C160 72 158 106 172 106" />
        <path class="s" d="M168 34 l4 4 -4 4 M168 102 l4 4 -4 4" />
      </g>
      <g class="c-godot">
        <rect class="f" x="178" y="10" width="106" height="56" rx="7" />
        <image :href="withBase('/icons/godot-editor/Godot.svg')" x="186" y="14" width="16" height="16" />
        <text x="207" y="27">Editor</text>
        <path class="s fine" d="M178 34 H284" />
        <rect class="d spin c-scene" x="194" y="42" width="16" height="16" rx="2" />
        <text class="mono ink" x="222" y="54">[Tool]</text>
      </g>
      <g class="c-scene">
        <rect class="f" x="178" y="78" width="106" height="56" rx="7" />
        <path class="d" d="M189 85 l9 5 -9 5 Z" />
        <text x="204" y="95">Play</text>
        <path class="s fine" d="M178 102 H284" />
        <g class="hop">
          <image :href="dogIcon" x="191" y="107" width="22" height="22" />
        </g>
        <path class="s fine" d="M190 129 h24" />
        <text class="mono ink" x="222" y="122">running</text>
      </g>
    </template>

    <template v-else-if="name === 'webgpu'">
      <g class="c-godot">
        <rect class="f" x="4" y="70" width="54" height="44" rx="8" />
        <text x="31" y="96" text-anchor="middle">Godot</text>
      </g>
      <g class="c-hot">
        <path class="s flow" d="M64 92 H84 M114 68 V52 M144 92 C158 92 156 120 170 120" />
        <path class="s" d="M80 88 l4 4 -4 4 M110 56 l4 -4 4 4 M166 116 l4 4 -4 4" />
        <g transform="translate(-6 32)">
          <path class="shade" style="--k: 45%" d="M90 41 H133.3 L111.7 78.5 Z" />
          <path class="shade" style="--k: 60%" d="M133.3 41 L144.2 59.8 H122.5 Z" />
          <path class="shade" style="--k: 72%" d="M122.5 59.8 H144.2 L133.3 78.5 Z" />
          <path class="shade" style="--k: 86%" d="M138.8 50.4 H149.6 L144.2 59.8 Z" />
          <path class="shade" style="--k: 100%" d="M144.2 41 L149.6 50.4 H138.8 Z" />
        </g>
        <text x="114" y="130" text-anchor="middle">WebGPU</text>
      </g>
      <g class="c-mute">
        <rect class="f" x="86" y="6" width="56" height="34" rx="5" />
        <path class="s" d="M114 40 V47 M103 47 H125" />
        <image :href="dogIcon" x="101" y="10" width="26" height="26" />
      </g>
      <g v-for="(browser, i) in browsers" :key="browser" class="c-mute" :transform="`translate(${160 + i * 4} ${6 + i * 19})`">
        <rect class="f" width="108" height="56" rx="5" />
        <circle v-for="x in [7, 12, 17]" :key="x" class="d" :cx="x" cy="9.5" r="1.5" />
        <text class="small ink" x="23" y="13">{{ browser }}</text>
        <template v-if="i === browsers.length - 1">
          <path class="s fine" d="M0 19 H108" />
          <image :href="dogIcon" x="40" y="23.5" width="28" height="28" />
        </template>
      </g>
    </template>

    <template v-else-if="name === 'wasm-threads'">
      <g class="c-mute">
        <rect class="f" x="10" y="6" width="268" height="132" rx="8" />
        <path class="s fine" d="M10 30 H278" />
        <circle v-for="x in [23, 31, 39]" :key="x" class="d" :cx="x" cy="18" r="2" />
        <rect class="s fine" x="54" y="13" width="150" height="10" rx="5" />
        <path class="s fine" d="M76 48 H262 M76 72 H262 M76 96 H262 M76 120 H262" />
        <text x="24" y="52">Main</text>
        <rect class="d" x="78" y="43" width="18" height="10" rx="3" />
        <rect class="d" x="168" y="43" width="14" height="10" rx="3" />
      </g>
      <g class="c-net">
        <text x="24" y="76">.NET</text>
        <rect class="f" x="78" y="67" width="62" height="10" rx="3" />
        <rect class="f" x="152" y="67" width="44" height="10" rx="3" />
        <rect class="f" x="208" y="67" width="54" height="10" rx="3" />
      </g>
      <g class="c-godot">
        <text x="24" y="100">Godot</text>
        <rect class="f" x="92" y="91" width="52" height="10" rx="3" />
        <rect class="f" x="154" y="91" width="72" height="10" rx="3" />
        <rect class="f" x="236" y="91" width="26" height="10" rx="3" />
      </g>
      <g class="c-hot">
        <text x="24" y="124">Audio</text>
        <path class="s flow" d="M78 120 q7 -5 14 0 t14 0 t14 0 q7 14 14 0 t14 0 t14 0 t14 0 q7 5 14 0 t14 0 t14 0 q7 -11 14 0 t14 0 t14 0" />
      </g>
    </template>

    <!-- Mid-frame input can reach the next step instead of waiting for the next frame. -->
    <template v-else-if="name === 'agile-flushing'">
      <g class="c-mute" text-anchor="middle">
        <text x="148" y="15">One frame</text>
        <text x="266" y="15">Next</text>
        <rect class="s dash" x="57" y="23" width="182" height="115" rx="7" />
        <path class="s dash" d="M283 23 H254 Q247 23 247 30 V131 Q247 138 254 138 H283" />
        <text x="28" y="72">Default</text>
        <text class="c-hot" x="28" y="126">Agile</text>
        <g v-for="y in [68, 122]" :key="y" :class="{ 'c-godot': y === 122 }" :transform="`translate(0 ${y})`">
          <g v-for="(step, i) in ['Physics', 'Physics', 'Idle']" :key="i" :transform="`translate(${92 + i * 56} 0)`">
            <rect class="f" x="-26" y="-11" width="52" height="22" rx="4" />
            <text class="small" y="4">{{ step }}</text>
          </g>
          <path class="f" d="M283 -11 H260 Q256 -11 256 -7 V7 Q256 11 260 11 H283" />
        </g>
      </g>
      <g class="c-scene">
        <path class="s dash" d="M120 41 H269 V52" />
        <path class="s" d="M265 48 l4 4 4 -4" />
        <g v-for="y in [41, 95]" :key="y">
          <text x="76" :y="y + 4">Input</text>
          <circle class="d" cx="120" :cy="y" r="3" />
          <circle class="d" cx="176" :cy="y" r="3" />
        </g>
      </g>
      <g v-for="x in [120, 176]" :key="x" class="c-hot" :transform="`translate(${x} 95)`">
        <path class="s flow" d="M5 0 Q28 0 28 11" />
        <path class="s" d="M24 7 l4 4 4 -4" />
      </g>
    </template>

    <template v-else-if="name === 'double'">
      <g class="c-hot grow">
        <path class="z" d="M24 122 V12 H227 A231 231 0 0 1 255 122 Z" />
        <path class="s flow" d="M227 12 A231 231 0 0 1 255 122" />
      </g>
      <text class="mono c-hot" x="219" y="33" text-anchor="end">double</text>
      <g class="c-scene">
        <path class="z" d="M24 122 V62 A60 60 0 0 1 84 122 Z" />
        <path class="s" d="M24 62 A60 60 0 0 1 84 122" />
        <text class="mono" x="33" y="100">float</text>
      </g>
      <g class="c-mute">
        <path class="s" d="M24 122 H270 M24 122 V12" />
        <path class="s dash grow" d="M24 122 L157 72" />
        <circle class="d" cx="24" cy="122" r="3" />
        <path class="d" d="M103 32 l1.5 5 5 1.5 -5 1.5 -1.5 5 -1.5 -5 -5 -1.5 5 -1.5 Z M213 87 l1 4 4 1 -4 1 -1 4 -1 -4 -4 -1 4 -1 Z" />
        <circle class="d" cx="136" cy="25" r="1.5" />
        <circle class="d" cx="122" cy="103" r="1.5" />
      </g>
      <g class="c-godot grow">
        <circle class="f" cx="176" cy="65" r="14" />
        <ellipse class="s" cx="176" cy="65" rx="24" ry="6" transform="rotate(-20 176 65)" />
      </g>
    </template>

    <template v-else-if="name === 'gdscript-il'">
      <g class="c-godot">
        <rect class="f" x="4" y="16" width="112" height="73" rx="7" />
        <text x="15" y="36">Player.gd</text>
        <path class="s fine" d="M4 45 H116" />
        <text class="mono ink" x="15" y="62">func heal():</text>
        <text class="mono" x="28" y="78">hp += 10</text>
      </g>
      <g class="c-hot">
        <text class="small" x="144" y="43" text-anchor="middle">MSBuild</text>
        <path class="s flow" d="M121 54 H163" />
        <path class="s" d="M158 49 l5 5 -5 5" />
      </g>
      <g class="c-net">
        <rect class="f" x="172" y="16" width="112" height="73" rx="7" />
        <text x="184" y="36">.NET assembly</text>
        <path class="s fine" d="M172 45 H284" />
        <text class="mono ink" x="184" y="62">IPlayer</text>
        <text class="mono" x="198" y="78">Heal()</text>
        <path class="s" d="M228 118 H246 V95 m-5 5 5 -5 5 5" />
        <rect class="f" x="58" y="104" width="170" height="28" rx="5" />
        <text x="71" y="122">C#</text>
        <text class="mono ink" x="101" y="122">player.Heal();</text>
      </g>
    </template>

    <template v-else-if="name === 'instances'">
      <g class="c-net">
        <rect class="f" x="6" y="8" width="276" height="128" rx="10" />
        <text x="20" y="30">.NET process</text>
      </g>
      <g v-for="(x, i) in [18, 106, 194]" :key="x" class="c-godot" :transform="`translate(${x} 42)`">
        <rect class="f" width="76" height="82" rx="7" />
        <text x="38" y="20" text-anchor="middle">Godot #{{ i + 1 }}</text>
        <g class="c-scene" :style="{ '--delay': `${i * 0.15}s` }">
          <rect class="f flow" x="10" y="30" width="56" height="42" rx="5" pathLength="184" />
          <circle v-if="i === 0" class="d flip" cx="38" cy="51" r="11" />
          <path v-else-if="i === 1" class="d spin tri" d="M38 37 l12.12 21 h-24.24 Z" />
          <rect v-else class="d spin" x="28" y="41" width="20" height="20" rx="2" />
        </g>
      </g>
    </template>

    <template v-else-if="name === 'uri'">
      <g class="c-mute">
        <rect class="f" x="4" y="10" width="150" height="124" rx="8" />
        <circle class="d c-hot" cx="18" cy="24" r="3" />
        <text class="ink" x="28" y="28">Lucky</text>
        <path class="s fine" d="M4 38 H154" />
        <g class="speech-bubble">
          <path class="f" d="M21 47 H120 Q126 47 126 53 V78 Q126 84 120 84 H12 l4 -6 V53 Q16 47 21 47 Z" />
          <text class="regular" x="25" y="62">Hey dogbot,</text>
          <text class="regular" x="25" y="77">join my game!</text>
        </g>
        <rect class="f" x="12" y="93" width="134" height="30" rx="6" />
        <rect class="f" x="176" y="10" width="108" height="124" rx="8" />
        <text class="ink" x="188" y="28">MyGame</text>
        <path class="s fine" d="M176 38 H284" />
      </g>
      <g class="c-hot">
        <text class="mono" x="79" y="111" text-anchor="middle">mygame://join/123</text>
        <path class="s fine" d="M23 115 H135" />
        <path class="s flow" d="M158 108 C171 108 158 61 172 61 M230 78 V92" />
        <path class="s" d="M168 57 l4 4 -4 4 M226 88 l4 4 4 -4" />
      </g>
      <g class="c-net">
        <rect class="f" x="184" y="48" width="92" height="26" rx="5" />
        <text class="mono" x="230" y="65" text-anchor="middle">UriOpened</text>
      </g>
      <g class="c-scene">
        <rect class="f" x="184" y="96" width="92" height="28" rx="5" />
        <text class="small" x="230" y="114" text-anchor="middle">Lucky's Lobby</text>
      </g>
    </template>

    <!-- Keep the endpoints in place so switching modes reveals the extra trip through the CPU. -->
    <template v-else-if="name === 'zero-copy' || name === 'readback'">
      <g class="c-godot">
        <rect class="f" x="4" y="35" width="60" height="44" rx="8" />
        <text x="34" y="61" text-anchor="middle">Godot</text>
      </g>
      <g class="c-mute">
        <rect class="s dash" x="98" y="8" width="80" height="80" rx="8" />
        <text x="138" y="27" text-anchor="middle">GPU</text>
        <rect class="f" x="212" y="8" width="72" height="80" rx="7" />
        <text x="248" y="27" text-anchor="middle">UI</text>
        <path class="s fine" d="M212 34 H284" />
      </g>
      <g class="c-hot">
        <path class="s flow" d="M70 57 H92" />
        <path class="s" d="M88 53 l4 4 -4 4" />
        <g v-for="x in [138, 248]" :key="x" :transform="`translate(${x} 57)`">
          <rect class="f" x="-26" y="-19" width="52" height="38" rx="4" />
          <image :href="dogIcon" x="-15" y="-15" width="30" height="30" />
        </g>
      </g>
      <g v-if="name === 'zero-copy'" class="c-hot">
        <path class="s flow" d="M184 57 H206" />
        <path class="s" d="M202 53 l4 4 -4 4" />
        <path class="s fine" d="M138 96 v6 H248 v-6" />
        <text x="193" y="118" text-anchor="middle">shared texture</text>
        <text x="193" y="134" text-anchor="middle">or DMA</text>
      </g>
      <g v-else>
        <g class="c-mute">
          <rect class="f" x="108" y="108" width="60" height="28" rx="5" />
          <path class="s" d="M103 115 h5 M103 122 h5 M103 129 h5 M168 115 h5 M168 122 h5 M168 129 h5" />
          <text x="138" y="126" text-anchor="middle">CPU</text>
        </g>
        <g class="c-hot">
          <path class="s flow" d="M138 92 V104 M178 122 H236 Q248 122 248 110 V94" />
          <path class="s" d="M134 100 l4 4 4 -4 M244 98 l4 -4 4 4" />
        </g>
      </g>
    </template>

    <template v-else-if="name === 'window-visibility'">
      <g
        v-for="(flag, i) in ['--hidden-window', '--no-taskbar']"
        :key="flag"
        :class="i === 0 ? 'c-godot' : 'c-hot'"
        :transform="`translate(${i === 0 ? 76 : 212} 0)`"
      >
        <text class="mono flag" y="16" text-anchor="middle">{{ flag }}</text>
        <rect :class="i === 0 ? 's dash' : 'f'" x="-59" y="27" width="118" height="74" rx="7" />
        <path class="s fine" d="M-59 49 H59" />
        <text y="42" text-anchor="middle">{{ i === 0 ? 'Off-screen' : 'MyGame' }}</text>
        <g :opacity="i === 0 ? 0.4 : 1">
          <g class="hop">
            <image :href="dogIcon" x="-17" y="56" width="34" height="34" />
            <path class="s fine" d="M-36 73 h10 M-32 79 h8" />
          </g>
          <path class="s fine" d="M-29 92 h48" />
          <path class="d c-scene" d="M34 59 l2 6 5 2 -5 2 -2 6 -2 -6 -5 -2 5 -2 Z" />
        </g>
      </g>
      <g class="c-mute">
        <rect class="f" x="17" y="113" width="254" height="25" rx="6" />
        <rect class="f" x="27" y="120" width="23" height="11" rx="3" />
        <rect class="f" x="57" y="120" width="23" height="11" rx="3" />
        <text class="mono" x="260" y="130" text-anchor="end">13:12</text>
      </g>
      <g class="c-hot">
        <rect class="s dash" x="87" y="120" width="23" height="11" rx="3" />
        <path class="s" d="M96 123 l5 5 m0 -5 -5 5" />
      </g>
    </template>

    <template v-else-if="name === 'single-file'">
      <g class="c-hot">
        <path class="f" d="M184 12 H258 l18 18 V132 H184 Z" />
        <path class="s" d="M258 12 V30 H276" />
        <image :href="dogIcon" x="216" y="18" width="28" height="28" />
        <text class="mono" x="230" y="60" text-anchor="middle">Game.exe</text>
      </g>
      <g v-for="(file, i) in singleFiles" :key="file.label" :class="file.tone">
        <g :transform="`translate(10 ${10 + i * 33})`">
          <path class="f" d="M0 0 H84 l9 9 V25 H0 Z" />
          <path class="s fine" d="M84 0 V9 H93" />
          <text class="mono" x="12" y="16">{{ file.label }}</text>
        </g>
        <rect class="d" x="198" :y="72 + i * 12" width="64" height="7" rx="2" />
      </g>
      <g class="c-hot">
        <path class="s flow" d="M110 22 C144 22 138 72 176 72 M110 55 C136 55 138 72 176 72 M110 89 C136 89 138 72 176 72 M110 122 C144 122 138 72 176 72" />
        <path class="s" d="M172 68 l4 4 -4 4" />
      </g>
    </template>
  </svg>
</template>

<style>
.trick-svg {
  display: block;
  flex: none;
  color: var(--ed-text-3);
}

.trick-svg .c-godot { color: var(--id-godot); }
.trick-svg .c-net { color: var(--id-dotnet); }
.trick-svg .c-hot { color: var(--ed-accent); }
.trick-svg .c-mute { color: var(--ed-text-3); }
.trick-svg text.ink { fill: var(--ed-text-1); }
/* A game's own scene, warm against the cool Godot and .NET hues. */
.trick-svg .c-scene { color: var(--hue-amber); }

/* Keep outlines at the same weight as the panel border as the drawing scales. */
.trick-svg .f,
.trick-svg .s {
  vector-effect: non-scaling-stroke;
  stroke: currentColor;
  stroke-width: 1;
  stroke-linejoin: round;
}

/* The tint stays opaque so lines behind a shape do not show through. */
.trick-svg .f {
  fill: color-mix(in srgb, currentColor 9%, var(--trick-panel));
}

.trick-svg .tooltip {
  filter: drop-shadow(0 2px 2px rgb(0 0 0 / 24%));
}

.trick-svg .speech-bubble .f { fill: rgb(32 98 168 / 32%); }
.trick-svg .speech-bubble text { fill: var(--ed-text-1); }

.trick-svg .z {
  fill: color-mix(in srgb, currentColor 10%, transparent);
}

.trick-svg .s {
  fill: none;
  stroke-linecap: round;
}

.trick-svg .s.fine {
  opacity: 0.55;
}

.trick-svg .s.dash {
  stroke-dasharray: 3 3;
}

.trick-svg .d {
  fill: currentColor;
}

/* An opaque step (--k) between the panel and the hue; the matching stroke closes seams between neighbors. */
.trick-svg .shade {
  fill: color-mix(in srgb, currentColor var(--k), var(--trick-panel));
  stroke: color-mix(in srgb, currentColor var(--k), var(--trick-panel));
  stroke-width: 0.5;
  stroke-linejoin: round;
}

/* Spinning shapes pivot on their own centers, the equilateral triangle on its centroid, so each
   turn of --turn lands the shape on itself. */
.trick-svg .spin,
.trick-svg .flip {
  transform-box: fill-box;
  transform-origin: center;
}

.trick-svg .spin {
  --turn: 90deg;
}

/* The double-precision world, its distance line and planet grow out from the origin at (24, 122). */
.trick-svg .grow {
  transform-box: view-box;
  transform-origin: 24px 122px;
}

.trick-svg .spin.tri {
  --turn: 120deg;
  transform-origin: 50% 66.67%;
}

.trick-svg text {
  font-family: var(--vp-font-family-base);
  font-size: 13px;
  font-weight: 700;
  fill: color-mix(in srgb, currentColor 80%, var(--ed-text-1));
}

.trick-svg text.small {
  font-size: 12px;
}

.trick-svg text.regular {
  font-weight: 400;
}

.trick-svg text.mono {
  font-family: var(--vp-font-family-mono), monospace;
  font-size: 11px;
  font-weight: 400;
}

.trick-svg text.flag {
  font-size: 12px;
}
</style>
