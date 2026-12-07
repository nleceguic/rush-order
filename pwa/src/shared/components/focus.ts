// Keyboard focus for every interactive base component: the same ember outline the global
// :focus-visible rule draws, declared as utilities so a component's own rounded-* and
// outline classes cannot drop it.
export const focusVisible =
  'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ember'
