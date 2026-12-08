import type { MenuProduct, ProductOption, ProductOptionGroup } from '../types'

/** Picked option ids per group id. */
export type OptionSelection = Record<string, string[]>

export interface PickedOption {
  group:  ProductOptionGroup
  option: ProductOption
}

// Money is added in cents: 8,50 + 7,00 + 1,10 must show 16,60 €, never 16,599999 €.
const toCents = (euros: number) => Math.round(euros * 100)

/**
 * A required single choice starts on its first option the kitchen can make, so the dish can be
 * added straight away at its menu price, as the menu card shows it.
 */
export function initialSelection(product: MenuProduct): OptionSelection {
  const selection: OptionSelection = {}
  for (const group of product.optionGroups) {
    const first = group.options.find((o) => o.isAvailable)
    selection[group.id] = group.required && group.selection === 'single' && first !== undefined ? [first.id] : []
  }
  return selection
}

export function selectionLimit(group: ProductOptionGroup): number {
  return group.selection === 'single' ? 1 : group.maxSelections ?? group.options.length
}

/** Picks an option in a single choice, or turns an extra on and off while it stays under the limit. */
export function toggleOption(
  selection: OptionSelection,
  group: ProductOptionGroup,
  optionId: string,
): OptionSelection {
  const current = selection[group.id] ?? []
  if (group.selection === 'single') return { ...selection, [group.id]: [optionId] }
  if (current.includes(optionId)) return { ...selection, [group.id]: current.filter((id) => id !== optionId) }
  if (current.length >= selectionLimit(group)) return selection
  return { ...selection, [group.id]: [...current, optionId] }
}

/** The picks in menu order, which is also the order the kitchen reads them in. */
export function pickedOptions(product: MenuProduct, selection: OptionSelection): PickedOption[] {
  return product.optionGroups.flatMap((group) => {
    const ids = selection[group.id] ?? []
    return group.options.filter((o) => ids.includes(o.id)).map((option) => ({ group, option }))
  })
}

/** Required groups still without a pick: the dish cannot be added until they have one. */
export function missingGroups(product: MenuProduct, selection: OptionSelection): ProductOptionGroup[] {
  return product.optionGroups.filter((g) => g.required && (selection[g.id] ?? []).length === 0)
}

export function unitPrice(product: MenuProduct, selection: OptionSelection): number {
  const cents = pickedOptions(product, selection)
    .reduce((sum, { option }) => sum + toCents(option.supplement), toCents(product.price))
  return cents / 100
}

export function linePrice(product: MenuProduct, selection: OptionSelection, quantity: number): number {
  return (toCents(unitPrice(product, selection)) * quantity) / 100
}

/** A dish with a required choice cannot go in the order from the menu card's quick add. */
export function needsChoice(product: MenuProduct): boolean {
  return product.optionGroups.some((g) => g.required)
}

/**
 * The group that sets the dish price, such as the portion size, shows full prices
 * ("Ración · 12 uds  15,50 €"); every other option shows what it adds ("+1,50 €").
 */
export function pricingGroupId(product: MenuProduct): string | undefined {
  return product.optionGroups.find(
    (g) => g.required && g.selection === 'single' && g.options.some((o) => o.supplement > 0),
  )?.id
}
