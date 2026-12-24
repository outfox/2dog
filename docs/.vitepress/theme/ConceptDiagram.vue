<!-- Architecture diagrams for concepts.md. Colors match custom.css tokens:
     Godot sky, .NET violet, 2dog lime, and amber for your game content. -->
<script lang="ts">
export type ConceptDiagramName = 'inversion' | 'hosts' | 'lifecycle' | 'layout'
</script>

<script setup lang="ts">
defineProps<{ name: ConceptDiagramName }>()
</script>

<template>
  <figure class="concept-diagram">
    <!-- Stock Godot process ownership vs 2dog inverted ownership. -->
    <svg
      v-if="name === 'inversion'"
      class="concept-svg"
      viewBox="0 0 680 284"
      role="img"
      aria-label="Stock Godot owns the process and loads .NET; 2dog flips this so your .NET host owns the process and drives embedded libgodot."
    >
      <g class="c-mute">
        <rect class="panel" x="10" y="10" width="302" height="264" rx="10" />
        <text class="kicker" x="26" y="34">STOCK GODOT</text>
        <text class="sub" x="26" y="51">Godot owns the process</text>
      </g>
      <g class="c-godot">
        <rect class="box" x="26" y="66" width="270" height="48" rx="6" />
        <text class="title" x="161" y="87" text-anchor="middle">Godot Process</text>
        <text class="meta" x="161" y="104" text-anchor="middle">owns startup, main loop &amp; exit</text>
      </g>
      <g class="c-mute">
        <path class="arrow" d="M161 114 V131" />
        <path class="arrow" d="M156 126 l5 5 5 -5" />
      </g>
      <g class="c-net">
        <rect class="box" x="26" y="134" width="270" height="48" rx="6" />
        <text class="title" x="161" y="155" text-anchor="middle">GodotSharp (.NET)</text>
        <text class="meta" x="161" y="172" text-anchor="middle">loaded inside Godot</text>
      </g>
      <g class="c-mute">
        <path class="arrow" d="M161 182 V199" />
        <path class="arrow" d="M156 194 l5 5 5 -5" />
      </g>
      <g class="c-scene">
        <rect class="box" x="26" y="202" width="270" height="54" rx="6" />
        <text class="title" x="161" y="225" text-anchor="middle">SceneTree &amp; Scripts</text>
        <text class="meta" x="161" y="242" text-anchor="middle">C#, GDScript, GDExtensions</text>
      </g>

      <g class="c-hot">
        <path class="arrow" d="M324 136 H356" />
        <path class="arrow" d="M350 131 l6 5 -6 5" />
        <path class="arrow" d="M356 148 H324" />
        <path class="arrow" d="M330 143 l-6 5 6 5" />
      </g>

      <g class="c-hot">
        <rect class="panel accent" x="368" y="10" width="302" height="264" rx="10" />
        <text class="kicker" x="384" y="34">WITH 2DOG</text>
      </g>
      <g class="c-mute">
        <text class="sub" x="384" y="51">Your .NET host owns the process</text>
      </g>
      <g class="c-net">
        <rect class="box" x="384" y="66" width="270" height="46" rx="6" />
        <text class="title" x="519" y="86" text-anchor="middle">.NET Host</text>
        <text class="meta" x="519" y="103" text-anchor="middle">Desktop · Web · Mobile · Editor · Tools · Tests</text>
      </g>
      <g class="c-hot">
        <path class="arrow" d="M519 112 V125" />
        <path class="arrow" d="M514 120 l5 5 5 -5" />
        <rect class="box" x="384" y="128" width="270" height="34" rx="6" />
        <text class="title" x="519" y="149" text-anchor="middle">twodog.Engine</text>
        <path class="arrow" d="M519 162 V175" />
        <path class="arrow" d="M514 170 l5 5 5 -5" />
      </g>
      <g class="c-godot">
        <rect class="box" x="384" y="178" width="270" height="34" rx="6" />
        <text class="title" x="519" y="199" text-anchor="middle">libgodot (shared library)</text>
      </g>
      <g class="c-mute">
        <path class="arrow" d="M519 212 V223" />
        <path class="arrow" d="M514 218 l5 5 5 -5" />
      </g>
      <g class="c-scene">
        <rect class="box" x="384" y="226" width="270" height="32" rx="6" />
        <text class="title" x="519" y="246" text-anchor="middle">GodotSharp · SceneTree · Scripts</text>
      </g>
    </svg>

    <!-- One Godot project shared across the editor and multiple .NET hosts. -->
    <svg
      v-else-if="name === 'hosts'"
      class="concept-svg"
      viewBox="0 0 680 252"
      role="img"
      aria-label="Your Godot project stays at the root for the stock Godot editor, while thin .gdignore host projects reference MyGame.csproj and NuGet packages."
    >
      <g class="c-godot">
        <rect class="box" x="14" y="34" width="136" height="62" rx="8" />
        <text class="title" x="82" y="61" text-anchor="middle">Godot Editor</text>
        <text class="meta" x="82" y="79" text-anchor="middle">edit scenes as usual</text>
      </g>
      <g class="c-godot">
        <path class="arrow" d="M150 65 H192" />
        <path class="arrow" d="M187 60 l5 5 -5 5" />
      </g>

      <g class="c-scene">
        <rect class="panel" x="196" y="14" width="288" height="102" rx="10" />
        <text class="kicker" x="212" y="35">MYGAME/ (SOLUTION ROOT)</text>
        <rect class="box" x="212" y="45" width="122" height="24" rx="4" />
        <text class="meta" x="273" y="61" text-anchor="middle">project.godot</text>
        <rect class="box" x="344" y="45" width="124" height="24" rx="4" />
        <text class="meta" x="406" y="61" text-anchor="middle">scenes/ &amp; assets</text>
        <rect class="box" x="212" y="77" width="256" height="26" rx="4" />
        <text class="meta" x="340" y="94" text-anchor="middle">MyGame.csproj (GodotSharp)</text>
      </g>

      <g class="c-hot">
        <rect class="box" x="526" y="34" width="140" height="62" rx="8" />
        <text class="title" x="596" y="61" text-anchor="middle">NuGet</text>
        <text class="meta" x="596" y="79" text-anchor="middle">2dog.engine + libgodot</text>
        <path class="arrow dash" d="M596 96 V136 H90" />
      </g>

      <g class="c-mute">
        <path class="arrow" d="M340 116 V136" />
        <path class="arrow" d="M90 136 H590" />
        <path class="arrow" d="M90 136 V162" />
        <path class="arrow" d="M256 136 V162" />
        <path class="arrow" d="M424 136 V162" />
        <path class="arrow" d="M590 136 V162" />
        <path class="arrow" d="M85 157 l5 5 5 -5 M251 157 l5 5 5 -5 M419 157 l5 5 5 -5 M585 157 l5 5 5 -5" />
        <text class="meta" x="340" y="153" text-anchor="middle">.gdignore subfolders reference MyGame.csproj</text>
      </g>

      <g class="c-net">
        <rect class="box" x="14" y="166" width="152" height="68" rx="8" />
        <text class="title" x="90" y="193" text-anchor="middle">MyGame.2dog</text>
        <text class="meta" x="90" y="212" text-anchor="middle">Desktop app</text>

        <rect class="box" x="180" y="166" width="152" height="68" rx="8" />
        <text class="title" x="256" y="193" text-anchor="middle">MyGame.web</text>
        <text class="meta" x="256" y="212" text-anchor="middle">Browser WASM</text>

        <rect class="box" x="348" y="166" width="152" height="68" rx="8" />
        <text class="title" x="424" y="193" text-anchor="middle">MyGame.avalonia</text>
        <text class="meta" x="424" y="212" text-anchor="middle">UI / Mobile host</text>

        <rect class="box" x="514" y="166" width="152" height="68" rx="8" />
        <text class="title" x="590" y="193" text-anchor="middle">MyGame.xunit</text>
        <text class="meta" x="590" y="212" text-anchor="middle">Automated tests</text>
      </g>
    </svg>

    <!-- Engine lifecycle from construction through the frame loop to teardown. -->
    <svg
      v-else-if="name === 'lifecycle'"
      class="concept-svg"
      viewBox="0 0 680 176"
      role="img"
      aria-label="Engine lifecycle: construct Engine, call Start to boot libgodot, drive frames with Update until quit, then dispose synchronously on desktop or asynchronously in the browser."
    >
      <g class="c-net">
        <rect class="box" x="14" y="24" width="132" height="56" rx="8" />
        <text class="title" x="80" y="48" text-anchor="middle">new Engine()</text>
        <text class="meta" x="80" y="66" text-anchor="middle">resolve content</text>
      </g>
      <g class="c-mute">
        <path class="arrow" d="M146 52 H172" />
        <path class="arrow" d="M167 47 l5 5 -5 5" />
      </g>

      <g class="c-hot">
        <rect class="box" x="176" y="24" width="108" height="56" rx="8" />
        <text class="title" x="230" y="48" text-anchor="middle">Start()</text>
        <text class="meta" x="230" y="66" text-anchor="middle">boot libgodot</text>
      </g>
      <g class="c-mute">
        <path class="arrow" d="M284 52 H310" />
        <path class="arrow" d="M305 47 l5 5 -5 5" />
      </g>

      <g class="c-godot">
        <rect class="box" x="314" y="24" width="182" height="56" rx="8" />
        <text class="title" x="405" y="48" text-anchor="middle">while (Update())</text>
        <text class="meta" x="405" y="66" text-anchor="middle">physics · render · input</text>
        <path class="arrow" d="M460 80 C460 106 350 106 350 83" />
        <path class="arrow" d="M345 88 l5 -5 5 5" />
        <text class="meta" x="405" y="117" text-anchor="middle">frame loop (your code + Godot)</text>
      </g>

      <g class="c-mute">
        <path class="arrow" d="M496 52 H522" />
        <path class="arrow" d="M517 47 l5 5 -5 5" />
      </g>

      <g class="c-net">
        <rect class="box" x="526" y="24" width="140" height="56" rx="8" />
        <text class="title" x="596" y="48" text-anchor="middle">Dispose()</text>
        <text class="meta" x="596" y="66" text-anchor="middle">Exited &amp; Completion</text>
      </g>

      <g class="c-mute">
        <rect class="panel" x="14" y="134" width="652" height="30" rx="6" />
        <text class="meta" x="340" y="153" text-anchor="middle">
          One active Engine per process — desktop disposes synchronously, browser asynchronously; restarts sequentially.
        </text>
      </g>
    </svg>

    <!-- Visual directory-tree diagram of the recommended 2dog project layout. -->
    <svg
      v-else-if="name === 'layout'"
      class="concept-svg"
      viewBox="0 0 680 382"
      role="img"
      aria-label="Project layout diagram: MyGame/ holds Godot files (project.godot, MyGame.csproj, scenes, scripts), .NET solution wiring (MyGame.slnx, Directory.Build.props, global.json), .gdignore nested hosts (MyGame.2dog with Properties/PublishProfiles, MyGame.web, MyGame.xunit), and .gdignore dist/ publish outputs."
    >
      <g class="c-mute">
        <rect class="panel" x="8" y="8" width="664" height="366" rx="10" />
        <path class="tree" d="M8 44 H672" />
        <text class="title" x="24" y="30">MyGame/</text>
        <text class="meta" x="92" y="30">Godot project &amp; .NET solution root</text>
      </g>

      <!-- Color legend -->
      <g class="c-scene">
        <circle class="dot" cx="440" cy="26" r="3.5" />
        <text class="meta" x="449" y="30">Godot</text>
      </g>
      <g class="c-net">
        <circle class="dot" cx="502" cy="26" r="3.5" />
        <text class="meta" x="511" y="30">.NET / hosts</text>
      </g>
      <g class="c-hot">
        <circle class="dot" cx="600" cy="26" r="3.5" />
        <text class="meta" x="609" y="30">dist/</text>
      </g>

      <!-- Subtle section separators -->
      <g class="c-mute">
        <path class="tree fine" d="M48 126 H656 M48 198 H656 M48 294 H656" />
        <!-- Main tree trunk + L1 branches -->
        <path
          class="tree"
          d="M28 44 V302 Q28 306 32 306 H44
             M28 66 H44 M28 90 H44 M28 114 H44
             M28 138 H44 M28 162 H44 M28 186 H44
             M28 210 H44 M28 258 H44 M28 282 H44"
        />
        <!-- L2 branches under MyGame.2dog/ and dist/ -->
        <path class="tree" d="M54 218 V230 Q54 234 58 234 H68" />
        <path class="tree" d="M54 314 V350 Q54 354 58 354 H68 M54 330 H68" />
      </g>

      <!-- Godot-visible root files -->
      <g class="c-scene">
        <circle class="dot" cx="52" cy="66" r="3" />
        <text class="node" x="62" y="70">project.godot</text>
        <circle class="dot" cx="52" cy="90" r="3" />
        <text class="node" x="62" y="94">MyGame.csproj</text>
        <circle class="dot" cx="52" cy="114" r="3" />
        <text class="node" x="62" y="118">scenes/  scripts/</text>
      </g>

      <!-- .NET solution root wiring -->
      <g class="c-net">
        <circle class="dot" cx="52" cy="138" r="3" />
        <text class="node" x="62" y="142">MyGame.slnx</text>
        <circle class="dot" cx="52" cy="162" r="3" />
        <text class="node" x="62" y="166">Directory.Build.props</text>
        <circle class="dot" cx="52" cy="186" r="3" />
        <text class="node" x="62" y="190">global.json</text>
      </g>

      <!-- Nested host folders (.gdignore) -->
      <g class="c-net">
        <circle class="dot" cx="52" cy="210" r="3" />
        <text class="node" x="62" y="214">MyGame.2dog/</text>
        <rect class="pill" x="166" y="201" width="62" height="16" rx="8" />
        <text class="pill-text" x="197" y="212" text-anchor="middle">.gdignore</text>

        <text class="node subnode" x="74" y="238">Properties/PublishProfiles/</text>

        <circle class="dot" cx="52" cy="258" r="3" />
        <text class="node" x="62" y="262">MyGame.web/</text>
        <rect class="pill" x="166" y="249" width="62" height="16" rx="8" />
        <text class="pill-text" x="197" y="260" text-anchor="middle">.gdignore</text>

        <circle class="dot" cx="52" cy="282" r="3" />
        <text class="node" x="62" y="286">MyGame.xunit/</text>
        <rect class="pill" x="166" y="273" width="62" height="16" rx="8" />
        <text class="pill-text" x="197" y="284" text-anchor="middle">.gdignore</text>
      </g>

      <!-- Publish output in dist/ (.gdignore) -->
      <g class="c-hot">
        <circle class="dot" cx="52" cy="306" r="3" />
        <text class="node" x="62" y="310">dist/</text>
        <rect class="pill" x="114" y="297" width="62" height="16" rx="8" />
        <text class="pill-text" x="145" y="308" text-anchor="middle">.gdignore</text>

        <text class="node subnode" x="74" y="334">MyGame.2dog/&lt;platform&gt;/</text>
        <text class="node subnode" x="74" y="358">MyGame.web/</text>
      </g>

      <!-- Right-aligned role annotations -->
      <g class="c-mute">
        <text class="meta" x="352" y="70">Godot settings &amp; main scene</text>
        <text class="meta" x="352" y="94">Single Godot C# game assembly</text>
        <text class="meta" x="352" y="118">Your scenes, assets, and scripts</text>

        <text class="meta" x="352" y="142">Solution for the game and all hosts</text>
        <text class="meta" x="352" y="166">Pinned 2dog &amp; Godot package versions</text>
        <text class="meta" x="352" y="190">Selects Microsoft.Testing.Platform</text>

        <text class="meta" x="352" y="214">Desktop host (Program.cs)</text>
        <text class="meta" x="352" y="238">win-x64, linux-x64, osx-arm64, win-x64-msix</text>
        <text class="meta" x="352" y="262">WebAssembly host (wwwroot/)</text>
        <text class="meta" x="352" y="286">Test host (BasicTests.cs)</text>

        <text class="meta" x="352" y="310">Published artifacts (cleaned per profile)</text>
        <text class="meta" x="352" y="334">Single-file / MSIX publish profile output</text>
        <text class="meta" x="352" y="358">Static site + index.html</text>
      </g>
    </svg>
  </figure>
</template>

<style scoped>
.concept-diagram {
  margin: 20px 0;
  padding: 0;
}

.concept-svg {
  display: block;
  width: 100%;
  height: auto;
  color: var(--ed-text-3);
}

.concept-svg .c-godot { color: var(--hue-sky); }
.concept-svg .c-net { color: var(--hue-violet); }
.concept-svg .c-hot { color: var(--ed-accent); }
.concept-svg .c-scene { color: var(--hue-amber); }
.concept-svg .c-mute { color: var(--ed-text-3); }

.concept-svg .panel {
  fill: var(--ed-dark-1);
  stroke: var(--ed-seam);
  stroke-width: 1.25;
}

.concept-svg .panel.accent {
  stroke: color-mix(in srgb, var(--ed-accent) 55%, var(--ed-seam));
}

.concept-svg .box {
  fill: color-mix(in srgb, currentColor 14%, var(--ed-raise));
  stroke: currentColor;
  stroke-width: 1.5;
}

.concept-svg .arrow {
  fill: none;
  stroke: currentColor;
  stroke-width: 1.5;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.concept-svg .arrow.dash {
  stroke-dasharray: 4 4;
  opacity: 0.75;
}

.concept-svg .kicker {
  font-family: var(--vp-font-family-mono), monospace;
  font-size: 11px;
  font-weight: 600;
  letter-spacing: 0.06em;
  fill: currentColor;
}

.concept-svg .title {
  font-family: var(--vp-font-family-mono), monospace;
  font-size: 12.5px;
  font-weight: 600;
  fill: var(--ed-text-1);
}

.concept-svg .sub {
  font-family: var(--vp-font-family-base), sans-serif;
  font-size: 12px;
  fill: var(--ed-text-2);
}

.concept-svg .meta {
  font-family: var(--vp-font-family-base), sans-serif;
  font-size: 11px;
  fill: var(--ed-text-2);
}

.concept-svg .tree {
  fill: none;
  stroke: var(--ed-seam);
  stroke-width: 1.25;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.concept-svg .tree.fine {
  stroke-dasharray: 2 4;
  opacity: 0.65;
}

.concept-svg .dot {
  fill: currentColor;
}

.concept-svg .node {
  font-family: var(--vp-font-family-mono), monospace;
  font-size: 12px;
  font-weight: 600;
  fill: var(--ed-text-1);
}

.concept-svg .node.subnode {
  font-weight: 400;
  fill: var(--ed-text-2);
}

.concept-svg .pill {
  fill: color-mix(in srgb, currentColor 14%, var(--ed-raise));
  stroke: color-mix(in srgb, currentColor 55%, var(--ed-seam));
  stroke-width: 1;
}

.concept-svg .pill-text {
  font-family: var(--vp-font-family-mono), monospace;
  font-size: 9.5px;
  fill: currentColor;
}
</style>
