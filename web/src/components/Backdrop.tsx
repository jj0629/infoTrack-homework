/**
 * Colour for the glass to bend and frost. Fixed, so it doesn't move as results change. Marked with
 * data-glisse-backdrop so the bending works in Firefox and Safari too, not only Chromium.
 */
export function Backdrop() {
  return (
    <div className="backdrop" data-glisse-backdrop="" aria-hidden="true">
      <span style={{ background: 'hsl(32 90% 60%)', left: '5%', top: '8%' }} />
      <span style={{ background: 'hsl(140 60% 45%)', right: '8%', top: '20%' }} />
      <span style={{ background: 'hsl(280 70% 60%)', left: '30%', top: '55%' }} />
      <span style={{ background: 'hsl(210 85% 55%)', right: '20%', bottom: '5%' }} />
    </div>
  )
}
