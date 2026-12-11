# Documentation site

`docs/` builds 2dog.dev with VitePress. These rules add to the root `AGENTS.md`; run commands from `docs/`.

## Layout

- Pages are Markdown in `content/`, the VitePress `srcDir`. Guides sit at the top level; `hosts/`,
  `configuration/`, `cli/`, `api/` and `known-issues/` hold references.
- `.vitepress/config.mts` holds the nav, sidebar and site metadata, `.vitepress/plugins/` the Markdown
  plugins and `.vitepress/theme/` styling and layout. The homepage is `content/index.md` frontmatter rendered
  by `theme/HomePage.vue` and `theme/home/`, so its text lives in those components.
- `npm run dev` and `npm run build` regenerate the ignored `content/public/llms.txt` and `llms-full.txt`;
  postbuild mirrors the Markdown into `.vitepress/dist/`. Edit sources, never generated output.
- statichost.eu builds and hosts 2dog.dev from pushes with `npm run build-ci`; there is no manual deploy.

## Pages

- Give every page frontmatter `title`, a quoted one-sentence `description` and a quoted `tagline`. The
  description becomes the meta description, the share text and the page's `llms.txt` entry. The tagline is
  the share card's invitation, written to the reader ("Learn how to publish your Godot C# game to the web."),
  not a summary; keep it under about 90 characters, or the build fails because the card copy does not fit.
- Topical pages may add a quoted, comma-separated `keywords` list of a few search phrases ("Godot xUnit, Godot
  C# unit testing"); they lead the site-wide list in `social-metadata.mjs`. Search engines rank on the title,
  description and copy, so put the phrase people search for there first; never stuff keywords.
- `.vitepress/social-images.mjs` composites 1200x630 PNGs into the build's `social/` directory: dark
  dot-grid background with an accent glow, a 304px-wide logo at top right and section pill at top left
  (sections map from the page path in `social-metadata.mjs`), page title and tagline below,
  a "Read the dogs!" button at bottom left, and the
  first article illustration at bottom right, at 2x with nearest-neighbor scaling, or at native size when 2x does not fit beside the copy. Use the vendored Atkinson Hyperlegible
  fonts for the copy. Prefer a matching non-`-big` PNG when available. Pages without artwork use
  `img/2dog-walkies.png`. Generated images are not sources.
- List a new page in the sidebar in `.vitepress/config.mts` and in the matching section of `SECTIONS` in
  `make-llms.mjs`. Pages that must stay out of the index go in `EXCLUDE`.
- When a page moves or merges, keep a redirect stub at the old path like `content/web.md`: `search: false`,
  a meta refresh, no title or description, listed in `EXCLUDE`. Point internal links at the new page.
- Each host has `hosts/<host>.md` and `configuration/<host>.md`. Group host and configuration lists into
  Console, Desktop, Web, Mobile and Testing, with hosts listed alphabetically within each group.
- Each visible CLI verb has `cli/<verb>.md`, linked from the sidebar as `/cli/<verb>`. `dnx-2dog.md` and the
  verb pages mention every visible option, and `cli/doctor.md` lists every check id in backticks. Keep
  `twodog/README.md` in step; `DocsDriftTests` checks all of this.

## Markdown

- Never hard-code versions: `:2dog-version:`, `:godot-version:` and `:natives-version:` resolve from
  `Directory.Build.props`, also inside code.
- `:gd-<name>:` and `:gd-<name>@<tint>:` render icons from `content/public/icons/`; unknown names or tints
  fail the build. Cards use `:::: columns` around `::: column <title>` blocks; the outer fence needs four
  colons. Callouts use `::: tip`, `::: info` and `::: warning`.
- Link pages without `.md`, site-absolute (`/hosts/web`) or relative (`./web#properties`). Link repository
  files through `https://github.com/outfox/2dog/tree/HEAD/`, which follows the default branch.
- Examples call the game `MyGame` and its hosts `MyGame.<host>`.
- Wrap prose near 80 columns. Use tables for options and properties, `bash` fences for commands and `text`
  fences for output.
- Avoid em-dashes, curly quotes and the ellipsis character. `node fix-typography.mjs <file>` replaces them;
  the local pre-commit hook runs it on staged Markdown, but not every checkout has that hook.

## Verify

```text
npm ci
npm test         # Page index and social metadata tests
npm run check    # Every page has metadata and one index entry
npm run build    # Also fails on dead internal links and unknown icons
dotnet test ../twodog.tests --filter "FullyQualifiedName~DocsDriftTests"   # After CLI page changes
```
