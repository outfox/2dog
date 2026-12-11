import { test } from 'node:test'
import assert from 'node:assert/strict'
import { unwrapShell } from './.vitepress/theme/shell-copy.mts'

test('collapses backslash continuations into one clean line', () => {
  const input = [
    'dotnet publish MyGame.2dog -c Release -r win-x64 \\',
    '  -p:PublishSingleFile=true -p:TwoDogEmbedPack=true \\',
    '  -p:IncludeNativeLibrariesForSelfExtract=true',
  ].join('\n')
  assert.equal(
    unwrapShell(input),
    'dotnet publish MyGame.2dog -c Release -r win-x64 -p:PublishSingleFile=true -p:TwoDogEmbedPack=true -p:IncludeNativeLibrariesForSelfExtract=true',
  )
})

test('handles CRLF, trailing spaces after backslash, and shell prompts', () => {
  const input = '$ dotnet publish MyGame.android -c Release \\  \r\n  -p:PublishAot=true\r\n'
  assert.equal(unwrapShell(input), 'dotnet publish MyGame.android -c Release -p:PublishAot=true')
})

test('keeps separate commands and heredocs on their own lines', () => {
  const separate = 'dnx 2dog add --web\ndotnet publish MyGame.web\n'
  assert.equal(unwrapShell(separate), 'dnx 2dog add --web\ndotnet publish MyGame.web')

  const mixed = 'R="U+0000-00FF"\nuv run pyftsubset a.ttf \\\n  --unicodes="$R"'
  assert.equal(unwrapShell(mixed), 'R="U+0000-00FF"\nuv run pyftsubset a.ttf --unicodes="$R"')
})

test('does not join lines ending with an escaped backslash', () => {
  assert.equal(unwrapShell('echo foo\\\\\necho bar'), 'echo foo\\\\\necho bar')
})
