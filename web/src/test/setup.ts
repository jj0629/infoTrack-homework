import '@testing-library/jest-dom/vitest' // adds DOM matchers such as toBeInTheDocument()
import { cleanup } from '@testing-library/react'

// jsdom (the fake browser tests run in) lacks some APIs Glisse uses for its glass effects.
// These stand-ins let components render; the effects themselves are checked by the Playwright
// tests in real browsers.
class ResizeObserverStub {
  observe() {}
  unobserve() {}
  disconnect() {}
}
globalThis.ResizeObserver ??= ResizeObserverStub as unknown as typeof ResizeObserver

// No WebGL/2D canvas: Glisse falls back to its simpler effect, as in a browser without WebGL.
HTMLCanvasElement.prototype.getContext = (() => null) as typeof HTMLCanvasElement.prototype.getContext

window.matchMedia ??= ((query: string) => ({
  matches: false,
  media: query,
  onchange: null,
  addEventListener() {},
  removeEventListener() {},
  addListener() {},
  removeListener() {},
  dispatchEvent: () => false,
})) as typeof window.matchMedia

// Pointer capture, used by Glisse's draggable switches and sliders.
Element.prototype.setPointerCapture ??= () => {}
Element.prototype.releasePointerCapture ??= () => {}
Element.prototype.hasPointerCapture ??= () => false

// <dialog> modal methods, if this jsdom version lacks them.
HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) {
  this.setAttribute('open', '')
}
HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) {
  this.removeAttribute('open')
}

afterEach(() => {
  cleanup()
  window.history.replaceState(null, '', '/') // every test starts at a clean URL
})
