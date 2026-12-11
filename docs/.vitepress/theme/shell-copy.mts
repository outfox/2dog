const SHELL_LANGS = new Set(['shellscript', 'shell', 'bash', 'sh', 'zsh'])
const CONTINUATION_RE = /(?<!\\)\\[ \t]*\r?\n/

// Collapse backslash line continuations so copied commands paste cleanly in any shell.
export function unwrapShell(text: string): string {
  return text
    .replace(/^ *(\$|>) /gm, '')
    .replace(/(?<!\\)[ \t]*\\[ \t]*\r?\n[ \t]*/g, ' ')
    .trim()
}

export async function copyToClipboard(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text)
    return true
  } catch {
    try {
      const ta = document.createElement('textarea')
      const prev = document.activeElement instanceof HTMLElement ? document.activeElement : null
      ta.value = text
      ta.setAttribute('readonly', '')
      ta.style.cssText = 'position:absolute;inset-inline-start:-9999px;font-size:12pt'
      document.body.appendChild(ta)
      ta.select()
      const ok = document.execCommand('copy')
      document.body.removeChild(ta)
      prev?.focus()
      return ok
    } catch {
      return false
    }
  }
}

let installed = false

// Capture before VitePress's bubble listener so continued shell blocks copy as one line.
export function installShellCopy(): void {
  if (installed || typeof window === 'undefined') return
  installed = true
  const timeouts = new WeakMap<HTMLElement, number>()

  window.addEventListener(
    'click',
    (e) => {
      const el = e.target
      if (!(el instanceof HTMLElement) || !el.matches('div[class*="language-"] > button.copy')) return
      const parent = el.parentElement
      const pre = parent?.querySelector('pre')
      if (!parent || !pre) return
      const lang = /language-(\w+)/.exec(parent.className)?.[1] || ''
      if (!SHELL_LANGS.has(lang)) return

      const clone = pre.cloneNode(true) as HTMLElement
      clone.querySelectorAll('.vp-copy-ignore, .diff.remove').forEach((n) => n.remove())
      clone.innerHTML = clone.innerHTML.replace(/\n+/g, '\n')
      const raw = clone.textContent || ''
      if (!CONTINUATION_RE.test(raw)) return

      e.stopImmediatePropagation()
      e.stopPropagation()
      void copyToClipboard(unwrapShell(raw)).then((ok) => {
        if (!ok) return
        el.classList.add('copied')
        window.clearTimeout(timeouts.get(el))
        timeouts.set(
          el,
          window.setTimeout(() => {
            el.classList.remove('copied')
            el.blur()
            timeouts.delete(el)
          }, 2000),
        )
      })
    },
    true,
  )
}
