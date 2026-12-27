import { useState } from 'react'
import { Plus } from 'lucide-react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { PendingButton } from '@/components/ui/pending-button'
import { Checkbox } from '@/components/ui/checkbox'
import { Dialog, DialogTrigger, DialogContent, DialogHeader, DialogTitle, DialogDescription, DialogFooter, DialogClose } from '@/components/ui/dialog'
import { AlertDialog, AlertDialogTrigger, AlertDialogContent, AlertDialogHeader, AlertDialogTitle, AlertDialogDescription, AlertDialogFooter, AlertDialogAction, AlertDialogCancel } from '@/components/ui/alert-dialog'
import { DropdownMenu, DropdownMenuTrigger, DropdownMenuContent, DropdownMenuLabel, DropdownMenuItem, DropdownMenuCheckboxItem, DropdownMenuSeparator, DropdownMenuRadioGroup, DropdownMenuRadioItem } from '@/components/ui/dropdown-menu'
import { t, type UiTextKey } from '@/lib/uiText'
import type { ButtonVariants } from '@/components/ui/button-variants'

const variants = [
  ['default', 'suite.primary'], ['secondary', 'suite.secondary'], ['outline', 'suite.outline'],
  ['ghost', 'suite.ghost'], ['link', 'suite.link'], ['destructive', 'suite.danger'],
] as const satisfies readonly [ButtonVariants['variant'], UiTextKey][]
const sizes = [['sm', 'suite.small'], ['default', 'suite.medium'], ['lg', 'suite.large']] as const

export function ActionExamples() {
  const [last, setLast] = useState<UiTextKey>()
  const [pending, setPending] = useState(false)
  return <>
    <div className="flex min-w-0 flex-wrap items-center gap-2">
      {variants.map(([variant, label]) => <Button key={variant} type="button" variant={variant} onClick={() => setLast(label)}>{t(label)}</Button>)}
    </div>
    <div className="flex min-w-0 flex-wrap items-center gap-2">
      {sizes.map(([size, label]) => <Button key={size} type="button" variant="outline" size={size} onClick={() => setLast(label)}>{t(label)}</Button>)}
      <Button type="button" variant="outline" size="icon" aria-label={t('suite.icon')} onClick={() => setLast('suite.icon')}><Plus className="size-4" aria-hidden="true"/></Button>
      <Button type="button" disabled>{t('suite.disabled')}</Button>
    </div>
    <div className="space-y-2 rounded-md border bg-background p-3">
      <label className="flex min-w-0 items-center gap-2 text-sm"><Checkbox checked={pending} onCheckedChange={setPending}/>{t('suite.pendingToggle')}</label>
      <PendingButton type="button" pending={pending} pendingLabel={t('suite.pending')} onClick={() => setLast('suite.operation')}>{t('suite.operation')}</PendingButton>
    </div>
    <p role="status" className="min-w-0 break-words text-sm text-muted-foreground">{last ? t('suite.selected', { label: t(last) }) : t('suite.noAction')}</p>
  </>
}

export function OverlayExamples() {
  const [last, setLast] = useState<UiTextKey>()
  const [remember, setRemember] = useState(false)
  const [choice, setChoice] = useState('a')
  function notify() { toast.success(t('suite.toastMessage')); setLast('suite.toastMessage') }
  return <>
    <div className="flex min-w-0 flex-wrap gap-2">
      <Dialog>
        <DialogTrigger asChild><Button type="button" variant="outline">{t('suite.showDialog')}</Button></DialogTrigger>
        <DialogContent>
          <DialogHeader><DialogTitle>{t('suite.dialogTitle')}</DialogTitle><DialogDescription>{t('suite.dialogDescription')}</DialogDescription></DialogHeader>
          <DialogFooter><DialogClose asChild><Button type="button">{t('common.close')}</Button></DialogClose></DialogFooter>
        </DialogContent>
      </Dialog>
      <AlertDialog>
        <AlertDialogTrigger asChild><Button type="button" variant="destructive">{t('suite.showConfirm')}</Button></AlertDialogTrigger>
        <AlertDialogContent>
          <AlertDialogHeader><AlertDialogTitle>{t('suite.confirmTitle')}</AlertDialogTitle><AlertDialogDescription>{t('suite.confirmDescription')}</AlertDialogDescription></AlertDialogHeader>
          <AlertDialogFooter><AlertDialogCancel>{t('common.cancel')}</AlertDialogCancel><AlertDialogAction onClick={() => setLast('suite.confirmed')}>{t('common.confirm')}</AlertDialogAction></AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
      <DropdownMenu>
        <DropdownMenuTrigger asChild><Button type="button" variant="outline">{t('suite.showMenu')}</Button></DropdownMenuTrigger>
        <DropdownMenuContent align="start">
          <DropdownMenuLabel>{t('suite.menuLabel')}</DropdownMenuLabel>
          <DropdownMenuItem onSelect={() => setLast('suite.actionA')}>{t('suite.actionA')}</DropdownMenuItem>
          <DropdownMenuCheckboxItem checked={remember} onCheckedChange={setRemember}>{t('suite.remember')}</DropdownMenuCheckboxItem>
          <DropdownMenuSeparator/>
          <DropdownMenuRadioGroup value={choice} onValueChange={setChoice}>
            <DropdownMenuRadioItem value="a">{t('suite.optionA')}</DropdownMenuRadioItem>
            <DropdownMenuRadioItem value="b">{t('suite.optionB')}</DropdownMenuRadioItem>
          </DropdownMenuRadioGroup>
          <DropdownMenuItem disabled>{t('suite.disabled')}</DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>
      <Button type="button" variant="secondary" onClick={notify}>{t('suite.toast')}</Button>
    </div>
    <div className="rounded-md border bg-background p-3 text-sm text-muted-foreground">
      <p role="status">{last ? t('suite.selected', { label: t(last) }) : t('suite.noAction')}</p>
      <p className="mt-2">{t('suite.category')}: {t(choice === 'a' ? 'suite.optionA' : 'suite.optionB')}</p>
    </div>
  </>
}
