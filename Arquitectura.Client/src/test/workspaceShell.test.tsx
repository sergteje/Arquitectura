import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { WorkspaceShell, type WorkspaceSection } from '@/components/workspace/WorkspaceShell'
import { createMemoryStorage } from './persistenceTestUtils'
import { parseSearchHits } from '@/components/workspace/searchHits'

const sections:WorkspaceSection[]=[
  {id:'requests',label:'labRequests.title',content:<div>Request content</div>},
  {id:'jobs',label:'jobs.title',content:<div>Job content</div>},
]
beforeEach(()=>vi.stubGlobal('localStorage',createMemoryStorage()))
afterEach(()=>{cleanup();vi.unstubAllGlobals()})
describe('workspace shell',()=>{
  it('only changes tabs after guarded navigation; keeps state and closes safely',()=>{
    let pending:(()=>void)|undefined
    const guard=vi.fn((next:()=>void)=>{pending=next})
    render(<WorkspaceShell sections={sections} storageKey="actor-a-org-a" requestLeave={guard}/>)
    expect(screen.getByText('Request content')).toBeVisible()
    expect(screen.getByText('Job content')).toBeVisible()
    fireEvent.click(screen.getByRole('button',{name:'Solicitudes de laboratorio',exact:true}))
    expect(guard).toHaveBeenCalledTimes(1)
    expect(screen.getByText('Job content')).toBeVisible()
    // Actual confirmation happens through the caller's single form leave guard.
    const action=pending!
    // fireEvent batches the event and state update.
    render(<button onClick={action}>confirm test</button>)
    fireEvent.click(screen.getByRole('button',{name:'confirm test'}))
    expect(screen.getByRole('tab',{name:'Solicitudes de laboratorio'})).toHaveAttribute('aria-selected','true')
    expect(screen.getByText('Job content')).not.toBeVisible()
    fireEvent.click(screen.getByRole('button',{name:'Cerrar pestaña: Solicitudes de laboratorio'}))
    expect(screen.getByRole('tab',{name:'Solicitudes de laboratorio'})).toBeVisible()
    const close=pending!
    render(<button onClick={close}>close test</button>)
    fireEvent.click(screen.getByRole('button',{name:'close test'}))
    expect(screen.queryByRole('tab',{name:'Solicitudes de laboratorio'})).not.toBeInTheDocument()
    expect(screen.getByText('Job content')).toBeVisible()
  })
  it('persists navigation-only favorites per user/scope, ignores unavailable sections',()=>{
    const go=(action:()=>void)=>action()
    const key='actor-a-org-a'
    const a=render(<WorkspaceShell sections={sections} storageKey={key} requestLeave={go}/>)
    const toggle=screen.getByRole('button',{name:'Marcar favorito: Mis trabajos'})
    fireEvent.click(toggle);expect(toggle).toHaveAttribute('aria-pressed','true')
    expect(JSON.parse(localStorage.getItem(key)!)).toEqual(['jobs'])
    a.unmount()
    const b=render(<WorkspaceShell sections={sections} storageKey="actor-a-org-b" requestLeave={go}/>)
    expect(screen.getByRole('button',{name:'Marcar favorito: Mis trabajos'})).toHaveAttribute('aria-pressed','false')
    b.unmount()
    render(<WorkspaceShell sections={[sections[0]]} storageKey={key} requestLeave={go}/>)
    expect(within(screen.getByRole('navigation')).queryByText('Mis trabajos')).not.toBeInTheDocument()
  })
  it('only returns canonical bounded identities and subject from authorized server rows',()=>{
    expect(parseSearchHits([{Id:'9007199254740993',Subject:'Exact',Notes:'not shown'},{Id:9007199254740992,Subject:'Wrong'},{Id:'9007199254740993',Subject:'Duplicate'}])).toEqual([{id:'9007199254740993',subject:'Exact'}])
    expect(parseSearchHits(Array.from({length:11},()=>({Id:'1',Subject:'overflow'})))).toEqual([])
  })
})
