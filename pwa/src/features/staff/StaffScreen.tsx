import type { ReactNode } from 'react'
import { LanguageSwitcher } from '@features/menu/components/LanguageSwitcher'

/** The frame of the two pages meant for the restaurant's staff, who arrive from an email. */
export function StaffScreen({ title, intro, children }: { title: string; intro: string; children: ReactNode }) {
  return (
    <div className="mx-auto flex min-h-dvh max-w-md flex-col bg-light-bg text-light-text">
      <header className="flex flex-col gap-4 bg-light-inverse px-6 pt-6 pb-8 text-light-inverse-text">
        <div className="flex justify-end">
          <LanguageSwitcher />
        </div>
        <h1 className="text-28 leading-tight font-bold tracking-tight">{title}</h1>
        <p className="text-14 text-light-inverse-text-secondary">{intro}</p>
      </header>
      <main id="main-content" className="flex flex-col gap-6 px-6 py-6">{children}</main>
    </div>
  )
}
