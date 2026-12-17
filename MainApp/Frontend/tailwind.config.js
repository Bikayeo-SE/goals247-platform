/** @type {import('tailwindcss').Config} */
module.exports = {
  content: [
    "./src/**/*.{html,ts}",
  ],
  theme: {
    extend: {
      colors: {
        // Semantic tokens (driven by CSS variables in src/styles.css)
        brand: 'rgb(var(--c-brand) / <alpha-value>)',
        canvas: 'rgb(var(--c-canvas) / <alpha-value>)',
        surface: 'rgb(var(--c-surface) / <alpha-value>)',
        ink: 'rgb(var(--c-ink) / <alpha-value>)',
        live: 'rgb(var(--c-live) / <alpha-value>)',
        danger: 'rgb(var(--c-danger) / <alpha-value>)',
        info: 'rgb(var(--c-info) / <alpha-value>)',
        border: 'rgb(var(--c-border) / <alpha-value>)',

        // Legacy aliases (old names kept to reduce template changes)
        obsidian: 'rgb(var(--c-canvas) / <alpha-value>)',
        accent: 'rgb(var(--c-danger) / <alpha-value>)'
      },
      fontFamily: {
        score: ['var(--font-display)', 'system-ui', 'sans-serif'],
        body: ['var(--font-body)', 'system-ui', 'sans-serif']
      }
    },
  },
  plugins: [],
}
