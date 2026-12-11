# Fonts

Self-hosted and **subset** for the web:

- **Atkinson Hyperlegible** (Regular, Bold, Italic, BoldItalic) – vendored from
  `google/fonts` (`ofl/atkinsonhyperlegible`, Braille Institute).
- **JetBrains Mono** (Regular) – vendored from `godot/thirdparty/fonts/`.

The ranges cover every non-ASCII character used anywhere in `docs/` – Latin-1,
Latin Extended-A, general punctuation, arrows, math operators, geometric
shapes, box drawing (the `├── └──` project trees), and currency. Share-card copy
uses these vendored fonts without requiring a system emoji font.

Regenerate after replacing a font, or after introducing a character outside
these ranges:

```bash
R="U+0000-00FF,U+0100-017F,U+2000-206F,U+2190-21FF,U+2200-22FF,U+25A0-25FF,U+2500-257F,U+20A0-20BF"
uv run --with fonttools --with brotli pyftsubset AtkinsonHyperlegible-Regular.ttf \
  --unicodes="$R" --layout-features='*' --flavor=woff2 \
  --output-file=AtkinsonHyperlegible-Regular.woff2
```

Both faces are SIL Open Font License 1.1 with no Reserved Font Name, so subsets
redistribute under the same license without renaming.
`LICENSE.AtkinsonHyperlegible.txt` and `LICENSE.JetBrainsMono.txt` travel with
them.
