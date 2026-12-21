import type { GridRenderer } from './types'

const fallbackRenderer: GridRenderer = () => null

function normalizeRendererId(id: string): string {
  return id.trim().toLowerCase()
}

export class RendererRegistry {
  private readonly renderers = new Map<string, GridRenderer>()

  constructor(initial?: Record<string, GridRenderer>) {
    if (initial) {
      for (const [id, renderer] of Object.entries(initial)) {
        this.register(id, renderer)
      }
    }
  }

  register(id: string, renderer: GridRenderer): this {
    const normalized = normalizeRendererId(id)
    if (normalized === '') {
      throw new Error('Renderer id is required')
    }

    this.renderers.set(normalized, renderer)
    return this
  }

  unregister(id: string): boolean {
    return this.renderers.delete(normalizeRendererId(id))
  }

  has(id: string): boolean {
    return this.renderers.has(normalizeRendererId(id))
  }

  resolve(id?: string | null): GridRenderer {
    if (id) {
      const renderer = this.renderers.get(normalizeRendererId(id))
      if (renderer) {
        return renderer
      }
    }

    return this.renderers.get('text') ?? fallbackRenderer
  }

  list(): string[] {
    return [...this.renderers.keys()]
  }
}
