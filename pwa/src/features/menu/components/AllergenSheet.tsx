import { Check } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '@shared/components/Button'
import { Sheet } from '@shared/components/Sheet'
import { isKnownAllergen, type AllergenOption } from '../utils/allergens'

interface AllergenSheetProps {
  open:         boolean
  onOpenChange: (open: boolean) => void
  options:      AllergenOption[]
  excluded:     readonly string[]
  onChange:     (ids: string[]) => void
  /** Dishes left on the menu with the current filters. */
  dishCount:    number
}

export function AllergenSheet({ open, onOpenChange, options, excluded, onChange, dishCount }: AllergenSheetProps) {
  const { t } = useTranslation()

  const label = (option: AllergenOption) =>
    isKnownAllergen(option.id)
      ? t(`menu.allergens.${option.id}`)
      : option.raw.charAt(0).toLocaleUpperCase() + option.raw.slice(1)

  const toggle = (id: string) =>
    onChange(excluded.includes(id) ? excluded.filter((e) => e !== id) : [...excluded, id])

  return (
    <Sheet
      open={open}
      onOpenChange={onOpenChange}
      title={t('menu.allergenSheet.title')}
      description={t('menu.allergenSheet.description')}
      footer={
        <div className="flex gap-3">
          <Button
            variant="secondary"
            size={56}
            disabled={excluded.length === 0}
            onClick={() => onChange([])}
            className="flex-1"
          >
            {t('menu.allergenSheet.clear')}
          </Button>
          <Button size={56} onClick={() => onOpenChange(false)} className="flex-1">
            {t('menu.allergenSheet.done', { count: dishCount })}
          </Button>
        </div>
      }
    >
      {options.length === 0 ? (
        <p className="py-4 text-14 text-light-text-muted">{t('menu.allergenSheet.none')}</p>
      ) : (
        <ul className="flex flex-col">
          {options.map((option) => {
            const checked = excluded.includes(option.id)
            return (
              <li key={option.id} className="border-b border-light-divider last:border-b-0">
                <label className="flex min-h-touch cursor-pointer items-center gap-3 py-1 text-15 font-medium">
                  <input
                    type="checkbox"
                    checked={checked}
                    onChange={() => toggle(option.id)}
                    className="peer sr-only"
                  />
                  <span
                    aria-hidden="true"
                    className={[
                      'flex h-6 w-6 flex-none items-center justify-center rounded-sm border-2',
                      'peer-focus-visible:outline-2 peer-focus-visible:outline-offset-2 peer-focus-visible:outline-ember',
                      checked ? 'border-light-inverse bg-light-inverse text-light-inverse-text' : 'border-light-border-strong bg-light-surface',
                    ].join(' ')}
                  >
                    {checked && <Check className="h-4 w-4" strokeWidth={3} />}
                  </span>
                  {label(option)}
                </label>
              </li>
            )
          })}
        </ul>
      )}
    </Sheet>
  )
}
