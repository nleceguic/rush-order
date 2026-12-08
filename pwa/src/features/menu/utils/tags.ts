import type { ChipTone } from '@shared/components/Chip'
import type { ProductTag } from '../types'

// Only the tags the visual system has a colour for are shown on a dish.
export const DISH_TAG_TONES: Partial<Record<ProductTag, ChipTone>> = {
  popular:    'popular',
  vegan:      'vegan',
  glutenFree: 'gluten-free',
}

export function visibleTags(tags: ProductTag[] | undefined): { tag: ProductTag; tone: ChipTone }[] {
  return (tags ?? []).flatMap((tag) => {
    const tone = DISH_TAG_TONES[tag]
    return tone === undefined ? [] : [{ tag, tone }]
  })
}
