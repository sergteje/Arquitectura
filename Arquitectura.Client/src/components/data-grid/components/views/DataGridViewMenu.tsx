import { localizedError } from '@/lib/problem'
import { useUiLocale, t } from '@/lib/uiText'
import { useEffect, useRef, useState } from 'react'
import { Bookmark, Star } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { Input } from '@/components/ui/input'
import { cn } from '@/lib/utils'
import type { DataTableRestAdapter } from '../../adapters/rest/dataTableRestAdapter'
import { useDataGridContext } from '../../core/DataGridContext'
import {
  useCreateGridView,
  useDeleteGridView,
  useGridViews,
  useSetDefaultGridView,
  useUpdateGridView,
} from '../../hooks'
import { preferencesFromState } from '../../persistence'
import type { GridView, GridViewConfiguration } from '../../types/grid'

export interface DataGridViewMenuProps {
  adapter?: DataTableRestAdapter
  className?: string
  label?: string
}

export function DataGridViewMenu({
  adapter,
  className,
  label = t('grid.views'),
}: DataGridViewMenuProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const scope = grid.adapter?.organizationScope
  const canShare = !scope || scope.permissions.includes('requests.read')
  const tableKey = grid.tableKey ?? grid.definition?.tableKey ?? ''
  const hookOptions = { adapter, enabled: Boolean(tableKey) }
  const viewsQuery = useGridViews(tableKey, hookOptions)
  const createView = useCreateGridView(tableKey, { adapter })
  const updateView = useUpdateGridView(tableKey, { adapter })
  const deleteView = useDeleteGridView(tableKey, { adapter })
  const setDefaultView = useSetDefaultGridView(tableKey, { adapter })

  const [open, setOpen] = useState(false)
  const [newName, setNewName] = useState('')
  const [newIsShared, setNewIsShared] = useState(false)
  const [editingId, setEditingId] = useState<number | null>(null)
  const [editName, setEditName] = useState('')
  const containerRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!open) return
    const onPointerDown = (event: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(event.target as Node)) {
        setOpen(false)
      }
    }
    document.addEventListener('mousedown', onPointerDown)
    return () => document.removeEventListener('mousedown', onPointerDown)
  }, [open])

  if (!tableKey) {
    return null
  }

  const views = viewsQuery.data ?? []
  const failure = createView.error ?? updateView.error ?? deleteView.error ?? setDefaultView.error ?? viewsQuery.error
  const error = failure ? localizedError(failure, t('api.gridViews')) : null

  const buildConfiguration = (): GridViewConfiguration => {
    const preferences = preferencesFromState(grid.visual, grid.query, grid.definition)
    const search = grid.query.search.trim()
    return {
      schemaVersion: 1,
      filters: grid.query.filters.map((filter) => ({ ...filter })),
      ...(grid.queryRequest.filterGroup ? { filterGroup: grid.queryRequest.filterGroup } : {}),
      search: search === '' ? null : grid.query.search,
      sorting: grid.query.sorting.map((entry) => ({ id: entry.id, desc: entry.desc })),
      groupBy: grid.query.groupBy.length > 0 ? [...grid.query.groupBy] : null,
      columns: preferences.columns,
      density: grid.visual.density,
      pageSize: grid.query.pageSize,
    }
  }

  const handleCreate = () => {
    const name = newName.trim()
    if (name === '') return
    createView.mutate(
      {
        name,
        description: null,
        configuration: buildConfiguration(),
        isShared: canShare && newIsShared,
      },
      {
        onSuccess: (created) => {
          setNewName('')
          setNewIsShared(false)
          grid.applyView(created)
        },
      },
    )
  }

  const beginRename = (view: GridView) => {
    setEditingId(view.id)
    setEditName(view.name)
  }

  const handleRename = (view: GridView) => {
    const name = editName.trim()
    if (name === '') return
    updateView.mutate(
      {
        id: view.id,
        request: {
          name,
          description: view.description,
          configuration: view.configuration,
          isShared: view.isShared,
        },
      },
      { onSuccess: () => setEditingId(null) },
    )
  }

  const handleShareChange = (view: GridView, isShared: boolean) => {
    if (!canShare) return
    updateView.mutate({
      id: view.id,
      request: {
        name: view.name,
        description: view.description,
        configuration: view.configuration,
        isShared,
      },
    })
  }

  return (
    <div
      ref={containerRef}
      className={cn('relative', className)}
      onKeyDown={(event) => {
        if (event.key === 'Escape') {
          setOpen(false)
        }
      }}
    >
      <Button
        type="button"
        variant="outline"
        size="sm"
        aria-haspopup="dialog"
        aria-expanded={open}
        onClick={() => setOpen((previous) => !previous)}
      >
        <Bookmark className="mr-2 h-4 w-4" aria-hidden="true" />
        {label}
      </Button>

      {open && (
        <div
          role="dialog"
          aria-label={t('grid.views')}
          className="absolute right-0 z-50 mt-1 w-80 rounded-md border border-border bg-popover p-3 text-popover-foreground shadow-md"
        >
          {viewsQuery.isLoading && <p className="text-sm text-muted-foreground">{t('grid.loadingViews')}</p>}

          {views.length > 0 && (
            <ul className="mb-3 space-y-1">
              {views.map((view) => (
                <li key={view.id} className="rounded-sm border border-border/60 p-1.5">
                  {view.isOwner && editingId === view.id ? (
                    <form
                      className="flex flex-wrap items-center gap-1"
                      onSubmit={(event) => {
                        event.preventDefault()
                        handleRename(view)
                      }}
                    >
                      <Input
                        aria-label={t('grid.renameView', { name: view.name })}
                        value={editName}
                        onChange={(event) => setEditName(event.target.value)}
                        className="h-8 w-40"
                      />
                      <Button type="submit" size="sm" disabled={editName.trim() === ''}>{t('grid.saveName')}
                      </Button>
                      <Button
                        type="button"
                        variant="ghost"
                        size="sm"
                        onClick={() => setEditingId(null)}
                      >{t('common.cancel')}
                      </Button>
                    </form>
                  ) : (
                    <div className="flex flex-wrap items-center gap-1">
                      <Button
                        type="button"
                        variant="ghost"
                        size="sm"
                        className="h-8"
                        aria-label={t('grid.applyView', { name: view.name })}
                        onClick={() => grid.applyView(view)}
                      >
                        {view.name}
                      </Button>
                      {!view.isOwner && (
                        <span className="text-xs text-muted-foreground">{t('grid.sharedReadOnly')}</span>
                      )}
                      {view.isOwner && view.isDefault && (
                        <span className="inline-flex items-center gap-0.5 text-xs text-muted-foreground">
                          <Star className="h-3 w-3" aria-hidden="true" />{t('grid.defaultView')}
                        </span>
                      )}
                      {view.isOwner && (
                        <>
                          {canShare && <label className="inline-flex items-center gap-1 text-xs text-muted-foreground">
                            <Checkbox
                              checked={view.isShared}
                              onCheckedChange={(checked) => handleShareChange(view, checked)}
                              aria-label={t('grid.shareNamedView', { name: view.name })}
                            />{t('grid.shared')}
                          </label>}
                          <Button
                            type="button"
                            variant="ghost"
                            size="sm"
                            className="h-8"
                            aria-label={t('grid.renameView', { name: view.name })}
                            onClick={() => beginRename(view)}
                          >{t('grid.rename')}
                          </Button>
                          {!view.isDefault && (
                            <Button
                              type="button"
                              variant="ghost"
                              size="sm"
                              className="h-8"
                              aria-label={t('grid.setDefaultView', { name: view.name })}
                              onClick={() => setDefaultView.mutate(view.id)}
                            >{t('grid.defaultView')}
                            </Button>
                          )}
                          <Button
                            type="button"
                            variant="ghost"
                            size="sm"
                            className="h-8 text-red-600 dark:text-red-400"
                            aria-label={t('grid.deleteView', { name: view.name })}
                            onClick={() => deleteView.mutate(view.id)}
                          >{t('common.delete')}
                          </Button>
                        </>
                      )}
                    </div>
                  )}
                </li>
              ))}
            </ul>
          )}

          {views.length === 0 && !viewsQuery.isLoading && (
            <p className="mb-3 text-sm text-muted-foreground">{t('grid.noViews')}</p>
          )}

          <form
            className="space-y-2 border-t border-border pt-3"
            onSubmit={(event) => {
              event.preventDefault()
              handleCreate()
            }}
          >
            <div className="flex items-center gap-1">
              <Input
                aria-label={t('grid.newViewName')}
                placeholder={t('grid.viewName')}
                value={newName}
                onChange={(event) => setNewName(event.target.value)}
                className="h-8"
              />
              <Button
                type="submit"
                size="sm"
                disabled={newName.trim() === '' || createView.isPending}
              >{t('grid.saveView')}
              </Button>
            </div>
            {canShare && <label className="flex items-center gap-2 text-xs text-muted-foreground">
              <Checkbox
                checked={newIsShared}
                onCheckedChange={(checked) => setNewIsShared(checked)}
                aria-label={t('grid.shareView')}
              />{t('grid.shareView')}
            </label>}
          </form>

          {error && (
            <p role="alert" className="mt-2 text-xs text-red-600 dark:text-red-400">
              {error}
            </p>
          )}
        </div>
      )}
    </div>
  )
}
