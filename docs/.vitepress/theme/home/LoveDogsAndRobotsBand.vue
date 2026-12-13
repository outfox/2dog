<!-- Two claims, each shown rather than told: the host loop and the xUnit test are trimmed from the
     template's own Program.cs and BasicTests.cs. -->
<script setup lang="ts">
import { withBase } from 'vitepress'
import { iconUrl } from './icons'
</script>

<template>
  <section class="home-section" id="love-dogs-and-robots" aria-labelledby="love-dogs-and-robots-title">
    <div class="home-wrap">
      <p class="home-kicker">
        <span class="gd-icon" :style="{ '--gd-icon': iconUrl('paw_print') }" aria-hidden="true"></span>2dog is Godot backwards
      </p>
      <h2 id="love-dogs-and-robots-title" class="home-h2">Love, Dogs + Robots<a class="home-anchor" href="#love-dogs-and-robots" aria-label="Permalink to this section">#</a></h2>
      <p class="home-intro">
        Your .NET code can run the game loop or load a single scene for a test.
      </p>
      <div class="why-grid">
        <article class="why-card">
          <h3>Wait, I have a Main Loop now?</h3>
          <p>
            Start Godot in <code>Main()</code>. Each call to <code>Update()</code> runs one frame.
            Close the game window to end the loop.
          </p>
          <pre class="why-code" tabindex="0" aria-label="C# host loop"><code><span class="k">using var</span> engine = <span class="k">new</span> <span class="t">Engine</span>(<span class="s">"MyGame"</span>, args: args);
engine.<span class="f">Start</span>();

<span class="c">// Update() returns false when Godot quits.</span>
<span class="k">while</span> (engine.<span class="f">Update</span>())
{
    <span class="c">// Your per-frame logic here</span>
}</code></pre>
          <a class="why-link" :href="withBase('/concepts')">Core concepts <span aria-hidden="true">→</span></a>
        </article>

        <article class="why-card">
          <h3>Test a scene in your IDE</h3>
          <p>
            This xUnit test loads <code>main.tscn</code> without opening a window
            and checks that the scene joins the tree.
          </p>
          <pre class="why-code" tabindex="0" aria-label="xUnit test"><code>[<span class="t">Collection</span>&lt;<span class="t">HeadlessCollection</span>&gt;]
<span class="k">public class</span> <span class="t">SceneTests</span>(<span class="t">HeadlessFixture</span> godot)
{
    [<span class="t">Fact</span>]
    <span class="k">public void</span> <span class="f">MainSceneLoads</span>()
    {
        <span class="k">using var</span> scene = <span class="t">GD</span>.<span class="f">Load</span>&lt;<span class="t">PackedScene</span>&gt;(<span class="s">"res://main.tscn"</span>);
        <span class="k">var</span> main = scene.<span class="f">Instantiate</span>();
        <span class="k">try</span>
        {
            godot.Tree.Root.<span class="f">AddChild</span>(main);
            <span class="t">Assert</span>.<span class="f">True</span>(main.<span class="f">IsInsideTree</span>());
        }
        <span class="k">finally</span> { main.<span class="f">Free</span>(); }
    }
}</code></pre>
          <a class="why-link" :href="withBase('/testing/')">Testing guide <span aria-hidden="true">→</span></a>
        </article>
      </div>
    </div>
  </section>
</template>

<style>
.why-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 20px;
  margin-top: 48px;
}

.why-card {
  display: flex;
  flex-direction: column;
  min-width: 0;
  padding: 28px;
  border: 1px solid var(--ed-seam);
  border-radius: 12px;
  background: var(--ed-dark-1);
}

.why-card h3 {
  margin: 0;
  font-size: 21px;
  line-height: 1.3;
  font-weight: 700;
}

.why-card p {
  margin: 10px 0 20px;
  font-size: 16px;
  color: var(--ed-text-2);
}

.why-code {
  margin: 0 0 20px;
  padding: 16px;
  border: 1px solid var(--ed-seam);
  border-radius: 8px;
  background: var(--code-bg);
  font-family: var(--vp-font-family-mono),monospace;
  font-size: 14px;
  line-height: 1.65;
  color: var(--ed-text-1);
}

.why-code {
  overflow-x: auto;
}

.why-link {
  margin-top: auto;
  font-weight: 600;
  color: var(--ed-accent);
  text-decoration: none;
}

.why-link:hover {
  text-decoration: underline;
}

@media (max-width: 1023px) {
  .why-grid {
    grid-template-columns: minmax(0, 1fr);
  }
}

@media (max-width: 719px) {
  .why-grid {
    margin-top: 32px;
  }

  .why-card {
    padding: 20px;
  }
}
</style>
