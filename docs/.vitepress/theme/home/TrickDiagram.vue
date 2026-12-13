<!-- One small schematic per New Trick, drawn 1:1 on a 240x120 canvas. Colors follow the page's names: Godot
     sky, .NET violet, and 2dog's lime for the path the trick adds; amber marks a game's scene and the rest stays
     neutral. -->
<script lang="ts">
export type Diagram =
  | 'uri'
  | 'webgpu'
  | 'instances'
  | 'double'
  | 'agile-flushing'
  | 'wasm-threads'
  | 'zero-copy'
  | 'single-file'
  | 'readback'
  | 'window-visibility'
  | 'inspector-docs'

// The parts a single-file publish folds in, in their owners' colors.
const singleFiles = [
  { label: 'libgodot', tone: 'c-godot' },
  { label: 'Game.pck', tone: 'c-godot' },
  { label: 'Game.dll', tone: 'c-net' },
  { label: 'ext.dll', tone: 'c-mute' },
]
</script>

<script setup lang="ts">
defineProps<{ name: Diagram }>()
</script>

<template>
  <svg class="trick-svg" viewBox="0 0 240 120" width="240" height="120" aria-hidden="true">
    <!-- A link in an instant messenger opens the game's window, where UriOpened joins the lobby. -->
    <template v-if="name === 'uri'">
      <g class="c-mute">
        <rect class="f" x="4" y="10" width="130" height="100" rx="4" />
        <path class="s" d="M4 23 H134" />
        <text class="xs" x="18" y="19">Lucky</text>
        <path class="z" d="M15 28 H93 a5 5 0 0 1 5 5 V50 a5 5 0 0 1 -5 5 H7 l3 -4 V33 a5 5 0 0 1 5 -5 Z" />
        <path class="s fine" d="M15 28 H93 a5 5 0 0 1 5 5 V50 a5 5 0 0 1 -5 5 H7 l3 -4 V33 a5 5 0 0 1 5 -5 Z" />
        <text class="xs" x="16" y="39">Hey dogbot,</text>
        <text class="xs" x="16" y="50">hop on mygame!</text>
        <path class="z" d="M15 60 H121 a5 5 0 0 1 5 5 V78 a5 5 0 0 1 -5 5 H7 l3 -4 V65 a5 5 0 0 1 5 -5 Z" />
        <path class="s fine" d="M15 60 H121 a5 5 0 0 1 5 5 V78 a5 5 0 0 1 -5 5 H7 l3 -4 V65 a5 5 0 0 1 5 -5 Z" />
        <rect class="s fine" x="10" y="91" width="118" height="12" rx="6" />
        <path class="s fine" d="M17 97 H52 M120 95 l3 2 -3 2" />
        <rect class="f" x="152" y="10" width="84" height="100" rx="4" />
        <path class="s" d="M152 23 H236" />
        <text class="xs" x="158" y="19">MyGame</text>
      </g>
      <g class="c-hot">
        <circle class="d" cx="12" cy="16" r="2" />
        <text class="xs" x="16" y="73">mygame://join/lucky</text>
        <path class="s" d="M16 77 H119" />
        <path class="s flow" d="M136 72 H150" />
        <path class="s" d="M146 68 l4 4 -4 4" />
      </g>
      <g class="c-net">
        <rect class="f" x="158" y="32" width="72" height="20" rx="4" />
        <text x="194" y="45.5" text-anchor="middle">UriOpened</text>
      </g>
      <g class="c-hot">
        <path class="s flow" d="M194 54 V66" />
        <path class="s" d="M190 62 l4 4 4 -4" />
      </g>
      <g class="c-scene">
        <rect class="f" x="158" y="68" width="72" height="33" rx="3" />
        <text class="sm" x="194" y="81" text-anchor="middle">join lobby</text>
        <text class="sm" x="194" y="94" text-anchor="middle">'lucky'</text>
      </g>
    </template>

    <!-- Godot renders through WebGPU (the logo's triangle strip, shaded like it) to a desktop window and a
         browser tab. -->
    <template v-else-if="name === 'webgpu'">
      <g class="c-godot">
        <rect class="f" x="8" y="40" width="56" height="40" rx="6" />
        <text x="36" y="64" text-anchor="middle">Godot</text>
      </g>
      <g class="c-hot">
        <path class="s flow" d="M66 60 H92" />
        <path class="s" d="M88 56 l4 4 -4 4" />
        <path class="shade" style="--k: 45%" d="M90 41 H133.3 L111.7 78.5 Z" />
        <path class="shade" style="--k: 60%" d="M133.3 41 L144.2 59.8 H122.5 Z" />
        <path class="shade" style="--k: 72%" d="M122.5 59.8 H144.2 L133.3 78.5 Z" />
        <path class="shade" style="--k: 86%" d="M138.8 50.4 H149.6 L144.2 59.8 Z" />
        <path class="shade" style="--k: 100%" d="M144.2 41 L149.6 50.4 H138.8 Z" />
        <text x="120" y="98" text-anchor="middle">WebGPU</text>
        <path class="s flow" d="M146 60 C160 60 160 36 176 36 M146 60 C160 60 160 86 176 86" />
        <path class="s" d="M172 32 l4 4 -4 4 M172 82 l4 4 -4 4" />
      </g>
      <g class="c-mute">
        <rect class="f" x="182" y="18" width="48" height="32" rx="3" />
        <path class="s" d="M206 50 V57 M196 58 H216" />
        <rect class="f" x="182" y="70" width="48" height="34" rx="3" />
        <path class="s" d="M182 78 H230" />
        <circle class="d" cx="187" cy="74" r="1.2" /><circle class="d" cx="191" cy="74" r="1.2" />
      </g>
      <g class="c-hot">
        <path class="d" d="M206 26 L214 41 H198 Z M206 82 L214 97 H198 Z" />
      </g>
    </template>

    <!-- Three isolated engines, each with its own scene, inside one .NET process. -->
    <template v-else-if="name === 'instances'">
      <g class="c-net">
        <rect class="f" x="8" y="8" width="224" height="104" rx="8" />
        <text x="18" y="26">.NET process</text>
      </g>
      <g v-for="(x, i) in [18, 88, 158]" :key="x" class="c-godot" :style="{ '--delay': `${i * 0.15}s` }">
        <rect class="f" :x="x" y="36" width="64" height="66" rx="6" />
        <text :x="x + 32" y="53" text-anchor="middle">Godot</text>
        <g class="c-scene">
          <!-- A whole number of 8-unit dashes, so the flowing outline has no seam. -->
          <rect class="f flow" :x="x + 8" y="60" width="48" height="34" rx="3" pathLength="160" />
          <circle v-if="i === 0" class="d flip" :cx="x + 32" cy="77" r="9" />
          <path v-else-if="i === 1" class="d spin tri" :d="`M${x + 32} 64.14 l12 20.78 h-24 Z`" />
          <rect v-else class="d spin" :x="x + 23" y="68" width="18" height="18" rx="2" />
        </g>
      </g>
    </template>

    <!-- How far from the origin the world stays precise: a small ring for float, most of the map for double. -->
    <template v-else-if="name === 'double'">
      <g class="c-hot grow">
        <path class="z" d="M24 104 V8 H194.9 A196 196 0 0 1 220 104 Z" />
        <path class="s flow" d="M194.9 8 A196 196 0 0 1 220 104" />
      </g>
      <g class="c-hot">
        <text x="194" y="24" text-anchor="end">double</text>
      </g>
      <g class="c-warn">
        <path class="z" d="M24 104 V56 A48 48 0 0 1 72 104 Z" />
        <path class="s" d="M24 56 A48 48 0 0 1 72 104" />
        <text x="28" y="80">float</text>
      </g>
      <g class="c-mute">
        <path class="s" d="M24 104 H232 M24 104 V8" />
        <path class="s dash grow" d="M24 104 L142 64" />
        <circle class="d" cx="24" cy="104" r="3" />
      </g>
      <g class="c-godot grow">
        <circle class="f" cx="150" cy="60" r="8" />
        <ellipse class="s" cx="150" cy="60" rx="14" ry="4" transform="rotate(-20 150 60)" />
      </g>
    </template>

    <!-- A browser tab with .NET, Godot and audio on their own threads, busy at the same time. -->
    <template v-else-if="name === 'wasm-threads'">
      <g class="c-mute">
        <rect class="f" x="8" y="8" width="224" height="104" rx="6" />
        <path class="s" d="M8 24 H232" />
        <circle class="d" cx="17" cy="16" r="2" /><circle class="d" cx="24" cy="16" r="2" />
        <circle class="d" cx="31" cy="16" r="2" />
        <rect class="s" x="44" y="12" width="120" height="8" rx="4" />
        <path class="s fine" d="M66 40 H222 M66 58 H222 M66 76 H222 M66 94 H222" />
        <text x="18" y="44">main</text>
        <rect class="d" x="68" y="36" width="14" height="8" rx="2" />
        <rect class="d" x="140" y="36" width="10" height="8" rx="2" />
      </g>
      <g class="c-net">
        <text x="18" y="62">.NET</text>
        <rect class="f" x="70" y="54" width="54" height="8" rx="2" />
        <rect class="f" x="132" y="54" width="36" height="8" rx="2" />
        <rect class="f" x="176" y="54" width="44" height="8" rx="2" />
      </g>
      <g class="c-godot">
        <text x="18" y="80">Godot</text>
        <rect class="f" x="80" y="72" width="44" height="8" rx="2" />
        <rect class="f" x="130" y="72" width="62" height="8" rx="2" />
        <rect class="f" x="198" y="72" width="22" height="8" rx="2" />
      </g>
      <g class="c-hot">
        <text x="18" y="98">audio</text>
        <path
          class="s flow"
          d="M68 94 q6 -6 12 0 t12 0 t12 0 t12 0 t12 0 t12 0 t12 0 t12 0 t12 0 t12 0 t12 0 t12 0 t12 0"
        />
      </g>
    </template>

    <!-- Godot and the UI share one GPU texture, so a frame never leaves the GPU. -->
    <template v-else-if="name === 'zero-copy'">
      <g class="c-godot">
        <rect class="f" x="8" y="40" width="52" height="40" rx="6" />
        <text x="34" y="64" text-anchor="middle">Godot</text>
      </g>
      <g class="c-mute">
        <rect class="s dash" x="74" y="22" width="84" height="74" rx="6" />
        <text x="80" y="35">GPU</text>
      </g>
      <g class="c-hot">
        <rect class="f" x="94" y="44" width="44" height="32" rx="2" />
        <path class="s fine" d="M105 44 V76 M116 44 V76 M127 44 V76 M94 55 H138 M94 66 H138" />
        <path class="s flow" d="M62 60 H90" />
        <path class="s" d="M86 56 l4 4 -4 4" />
        <path class="s flow" d="M140 60 H168" />
        <path class="s" d="M164 56 l4 4 -4 4" />
        <text x="116" y="112" text-anchor="middle">DMA</text>
      </g>
      <g class="c-mute">
        <rect class="f" x="172" y="18" width="60" height="84" rx="4" />
        <path class="s" d="M172 28 H232 M178 38 H190 M178 46 H188 M178 54 H190" />
      </g>
      <g class="c-hot">
        <rect class="f" x="194" y="34" width="32" height="62" rx="2" />
      </g>
    </template>

    <!-- The fallback: each frame leaves the GPU, passes through the CPU and lands in the UI as pixels. -->
    <template v-else-if="name === 'readback'">
      <g class="c-godot">
        <rect class="f" x="8" y="22" width="52" height="36" rx="6" />
        <text x="34" y="44" text-anchor="middle">Godot</text>
      </g>
      <g class="c-mute">
        <rect class="s dash" x="74" y="8" width="84" height="60" rx="6" />
        <text x="80" y="21">GPU</text>
        <path class="s" d="M104 82 V77 M112 82 V77 M120 82 V77 M128 82 V77 M104 106 V111 M112 106 V111 M120 106 V111 M128 106 V111" />
        <rect class="f" x="95" y="82" width="42" height="24" rx="4" />
        <text x="116" y="98" text-anchor="middle">CPU</text>
      </g>
      <g class="c-hot">
        <rect class="f" x="96" y="28" width="40" height="28" rx="2" />
        <path class="s fine" d="M106 28 V56 M116 28 V56 M126 28 V56 M96 37 H136 M96 47 H136" />
        <path class="s flow" d="M62 40 H92" />
        <path class="s" d="M88 36 l4 4 -4 4" />
        <path class="s flow" d="M116 58 V74" />
        <path class="s" d="M112 70 l4 4 4 -4" />
        <path class="s flow" d="M140 94 C156 94 152 64 168 64" />
        <path class="s" d="M164 60 l4 4 -4 4" />
      </g>
      <g class="c-mute">
        <rect class="f" x="172" y="18" width="60" height="84" rx="4" />
        <path class="s" d="M172 28 H232 M178 38 H190 M178 46 H188 M178 54 H190" />
      </g>
      <g class="c-hot">
        <rect class="f" x="194" y="34" width="32" height="62" rx="2" />
        <path class="s fine" d="M194 46 H226 M194 58 H226 M194 70 H226 M194 82 H226 M204 34 V96 M215 34 V96" />
      </g>
    </template>

    <!-- The engine, the game's pack, its assembly and a GDExtension fold into one executable. -->
    <template v-else-if="name === 'single-file'">
      <g v-for="(f, i) in singleFiles" :key="f.label" :class="f.tone">
        <path class="f" :d="`M8 ${12 + i * 26} h72 l8 8 v14 h-80 Z`" />
        <text x="14" :y="27 + i * 26">{{ f.label }}</text>
      </g>
      <g class="c-hot">
        <path
          class="s flow"
          d="M90 23 C116 23 120 60 144 60 M90 49 C112 49 120 60 144 60 M90 75 C112 75 120 60 144 60 M90 101 C116 101 120 60 144 60"
        />
        <path class="s" d="M140 56 l4 4 -4 4" />
        <path class="f" d="M154 14 h54 l16 16 v76 h-70 Z" />
        <path class="s" d="M208 14 v16 h16" />
        <text x="189" y="46" text-anchor="middle">Game.exe</text>
      </g>
      <g v-for="(f, i) in singleFiles" :key="f.label" :class="f.tone">
        <rect class="d" x="164" :y="56 + i * 11" width="50" height="7" rx="2" />
      </g>
    </template>

    <!-- Mid-frame input waits for the next frame by default; agile flushing delivers it before each physics and idle step. -->
    <template v-else-if="name === 'agile-flushing'">
      <g class="c-mute">
        <text class="xs" x="54" y="14">1 frame</text>
        <text class="xs" x="214" y="14">next</text>
        <rect class="s dash" x="52" y="18" width="152" height="96" rx="5" />
        <path class="s dash" d="M236 18 H216 a4 4 0 0 0 -4 4 V110 a4 4 0 0 0 4 4 H236" />
        <text class="xs" x="48" y="54" text-anchor="end">default</text>
        <rect class="f" x="58" y="42" width="40" height="18" rx="3" />
        <text class="xs" x="78" y="54" text-anchor="middle">phys</text>
        <rect class="f" x="108" y="42" width="40" height="18" rx="3" />
        <text class="xs" x="128" y="54" text-anchor="middle">phys</text>
        <rect class="f" x="158" y="42" width="40" height="18" rx="3" />
        <text class="xs" x="178" y="54" text-anchor="middle">idle</text>
        <path class="f" d="M236 42 H221 a3 3 0 0 0 -3 3 V57 a3 3 0 0 0 3 3 H236" />
        <path class="f" d="M236 88 H221 a3 3 0 0 0 -3 3 V103 a3 3 0 0 0 3 3 H236" />
      </g>
      <g class="c-warn">
        <path class="s dash" d="M105.5 30 H226 V40" />
        <path class="s" d="M223 37 l3 3 3 -3" />
      </g>
      <g class="c-godot">
        <rect class="f" x="58" y="88" width="40" height="18" rx="3" />
        <text class="xs" x="78" y="100" text-anchor="middle">phys</text>
        <rect class="f" x="108" y="88" width="40" height="18" rx="3" />
        <text class="xs" x="128" y="100" text-anchor="middle">phys</text>
        <rect class="f" x="158" y="88" width="40" height="18" rx="3" />
        <text class="xs" x="178" y="100" text-anchor="middle">idle</text>
      </g>
      <g class="c-hot">
        <text class="xs" x="48" y="100" text-anchor="end">agile</text>
        <path class="s flow" d="M106 74 C120 74 128 77 128 86" />
        <path class="s" d="M125 83 l3 3 3 -3" />
        <path class="s flow" d="M156 74 C170 74 178 77 178 86" />
        <path class="s" d="M175 83 l3 3 3 -3" />
      </g>
      <g class="c-scene">
        <text class="xs" x="97" y="33" text-anchor="end">input</text>
        <circle class="d" cx="103" cy="30" r="2.5" />
        <circle class="d" cx="153" cy="30" r="2.5" />
        <text class="xs" x="97" y="77" text-anchor="end">input</text>
        <circle class="d" cx="103" cy="74" r="2.5" />
        <circle class="d" cx="153" cy="74" r="2.5" />
      </g>
    </template>

    <!-- Two window visibility modes: --hidden-window renders off-screen; --no-taskbar stays visible without a taskbar button. -->
    <template v-else-if="name === 'window-visibility'">
      <g class="c-mute">
        <rect class="s dash" x="8" y="14" width="100" height="68" rx="4" />
        <path class="s fine" d="M8 27 H108" />
        <text class="xs" x="58" y="23" text-anchor="middle">off-screen</text>
        <rect class="f" x="8" y="94" width="224" height="16" rx="3" />
        <rect class="s fine" x="14" y="98" width="24" height="8" rx="2" />
        <rect class="s fine" x="44" y="98" width="24" height="8" rx="2" />
        <text class="xs" x="224" y="105" text-anchor="end">taskbar</text>
      </g>
      <g class="c-godot">
        <rect class="f" x="20" y="36" width="76" height="34" rx="3" />
        <text class="xs" x="58" y="51" text-anchor="middle">--hidden</text>
        <text class="xs" x="58" y="62" text-anchor="middle">-window</text>
      </g>
      <g class="c-hot">
        <rect class="f" x="128" y="14" width="104" height="68" rx="4" />
        <path class="s" d="M128 27 H232" />
        <text class="xs" x="180" y="23" text-anchor="middle">MyGame</text>
        <text class="sm" x="180" y="57" text-anchor="middle">--no-taskbar</text>
        <rect class="s dash" x="76" y="98" width="24" height="8" rx="2" />
        <path class="s fine" d="M85 100 l6 4 m0 -4 l-6 4" />
      </g>
    </template>

    <!-- A doc comment on an exported C# field becomes that property's tooltip in Godot's inspector. -->
    <template v-else-if="name === 'inspector-docs'">
      <g class="c-net">
        <rect class="f" x="8" y="30" width="104" height="58" rx="4" />
        <text class="xs" x="16" y="48">/// Glow radius.</text>
        <text class="xs" x="16" y="62">[Export]</text>
        <text class="xs" x="16" y="76">float Radius;</text>
      </g>
      <g class="c-hot">
        <path class="s flow" d="M114 59 H128" />
        <path class="s" d="M124 55 l4 4 -4 4" />
      </g>
      <g class="c-mute">
        <rect class="f" x="132" y="8" width="100" height="104" rx="4" />
        <path class="s" d="M132 22 H232" />
        <text class="xs" x="138" y="18">Inspector</text>
        <text class="xs" x="138" y="38">Radius</text>
        <rect class="s fine" x="190" y="29" width="36" height="12" rx="2" />
        <text class="xs" x="196" y="38">2.5</text>
        <text class="xs" x="138" y="56">Color</text>
      </g>
      <g class="c-scene">
        <rect class="d" x="190" y="47" width="36" height="12" rx="2" />
      </g>
      <g class="c-hot">
        <rect class="f" x="142" y="68" width="86" height="38" rx="3" />
        <text class="xs" x="148" y="82">Radius</text>
        <text class="xs" x="148" y="97">Glow radius.</text>
        <path class="d" d="M172 32 V44 l3 -3 2.5 5 2 -1 -2.5 -5 h4.5 Z" />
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
.trick-svg .c-warn { color: var(--ed-warning); }
.trick-svg .c-mute { color: var(--ed-text-3); }
/* A game's own scene, warm against the cool Godot and .NET hues. */
.trick-svg .c-scene { color: var(--hue-amber); }

/* f: tinted shape, z: tinted area without outline, s: line, d: solid mark. The f tint stays opaque, so lines
   behind a shape do not show through. */
.trick-svg .f {
  fill: color-mix(in srgb, currentColor 16%, var(--trick-panel));
  stroke: currentColor;
  stroke-width: 1.5;
}

.trick-svg .z {
  fill: color-mix(in srgb, currentColor 10%, transparent);
}

.trick-svg .s {
  fill: none;
  stroke: currentColor;
  stroke-width: 1.5;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.trick-svg .s.fine {
  stroke-width: 1;
  opacity: 0.55;
}

.trick-svg .s.dash {
  stroke-width: 1;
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

/* Shapes that turn on hover pivot on their own centers, the equilateral triangle on its centroid, so each
   turn of --turn lands the shape on itself. */
.trick-svg .spin,
.trick-svg .flip {
  transform-box: fill-box;
  transform-origin: center;
}

.trick-svg .spin {
  --turn: 90deg;
}

/* The double-precision world, its distance line and planet grow out from the origin at (24, 104). */
.trick-svg .grow {
  transform-box: view-box;
  transform-origin: 24px 104px;
}

.trick-svg .spin.tri {
  --turn: 120deg;
  transform-origin: 50% 66.67%;
}

.trick-svg text {
  font-family: var(--vp-font-family-mono), monospace;
  font-size: 11px;
  fill: currentColor;
}

.trick-svg text.sm {
  font-size: 10px;
}

.trick-svg text.xs {
  font-size: 9px;
}
</style>
