// theme-without-fonts: Atkinson Hyperlegible and JetBrains Mono are self-hosted
// from public/fonts instead of VitePress's bundled Inter — see custom.css.
import DefaultTheme from 'vitepress/theme-without-fonts'
import type { Theme } from 'vitepress'
import Layout from './Layout.vue'
import ConceptDiagram from './ConceptDiagram.vue'
import './custom.css'

export default {
  extends: DefaultTheme,
  Layout,
  enhanceApp({ app }) {
    app.component('ConceptDiagram', ConceptDiagram)
  }
} satisfies Theme
