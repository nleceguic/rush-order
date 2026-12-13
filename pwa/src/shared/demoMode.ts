// index.html says whether this deployment is the public demo, like it carries the API address:
// the production container writes it when it starts, so one build serves both.
function demoModeFromHtml(): boolean {
  if (typeof document === 'undefined') return false
  return document.querySelector('meta[name="demo-mode"]')?.getAttribute('content') === 'true'
}

export const DEMO_MODE: boolean = demoModeFromHtml()
