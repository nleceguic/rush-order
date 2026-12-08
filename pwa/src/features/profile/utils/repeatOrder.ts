import type { CartModifier } from '@shared/types'
import type { MenuCategory } from '@features/menu/types'
import {
  missingGroups, pickedOptions, selectionLimit, unitPrice, type OptionSelection,
} from '@features/menu/utils/options'

export interface HistoryOrderItem {
  productId: string
  name:      string
  quantity:  number
  unitPrice: number
  notes:     string | null
  /** As the kitchen read them: "Ración: Ración · 12 uds". */
  modifiers: string[]
  optionIds: string[]
}

export interface RepeatLine {
  productId: string
  name:      string
  price:     number
  quantity:  number
  modifiers: CartModifier[]
  notes?:    string
}

export type SkipReason = 'gone' | 'soldOut' | 'optionGone' | 'needsChoice'

export interface RepeatPlan {
  lines:   RepeatLine[]
  skipped: { name: string; reason: SkipReason }[]
}

/**
 * Rebuilds the lines of a past order against today's menu: today's names and prices, the same
 * options where they still exist. A line that cannot be made again as it was is left out and
 * reported, rather than added with something the guest did not choose.
 */
export function planRepeat(items: HistoryOrderItem[], categories: MenuCategory[]): RepeatPlan {
  const products = new Map(categories.flatMap((c) => c.products).map((p) => [p.id, p]))
  const plan: RepeatPlan = { lines: [], skipped: [] }

  for (const item of items) {
    const product = products.get(item.productId)
    if (product === undefined) {
      plan.skipped.push({ name: item.name, reason: 'gone' })
      continue
    }
    if (!product.isAvailable) {
      plan.skipped.push({ name: product.name, reason: 'soldOut' })
      continue
    }

    const selection: OptionSelection = {}
    let optionGone = false
    for (const id of item.optionIds) {
      const group = product.optionGroups.find((g) => g.options.some((o) => o.id === id && o.isAvailable))
      if (group === undefined) {
        optionGone = true
        break
      }
      selection[group.id] = [...(selection[group.id] ?? []), id]
    }
    // A choice that became single, or an extra limit that went down, no longer fits the picks.
    if (product.optionGroups.some((g) => (selection[g.id] ?? []).length > selectionLimit(g))) optionGone = true
    if (optionGone) {
      plan.skipped.push({ name: product.name, reason: 'optionGone' })
      continue
    }
    // Ordered before the dish had this choice: the guest has to make it now.
    if (missingGroups(product, selection).length > 0) {
      plan.skipped.push({ name: product.name, reason: 'needsChoice' })
      continue
    }

    plan.lines.push({
      productId: product.id,
      name:      product.name,
      price:     unitPrice(product, selection),
      quantity:  item.quantity,
      modifiers: pickedOptions(product, selection).map(({ group, option }) => ({
        optionId: option.id,
        name:     group.name,
        value:    option.name,
        price:    option.supplement,
      })),
      ...(item.notes !== null && item.notes !== '' ? { notes: item.notes } : {}),
    })
  }

  return plan
}
