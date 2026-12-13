import { describe, expect, it } from 'vitest'
import { render, screen } from '@testing-library/react'
import { DemoBanner } from './DemoBanner'

describe('DemoBanner', () => {
  it('says the data is reset every night on the demo', () => {
    render(<DemoBanner demo />)
    expect(screen.getByText('Demo · los datos se reinician cada noche')).toBeInTheDocument()
  })

  it('shows nothing on any other deployment', () => {
    const { container } = render(<DemoBanner demo={false} />)
    expect(container).toBeEmptyDOMElement()
  })
})
