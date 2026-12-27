import { useState,type KeyboardEvent } from 'react'
import { Button } from '@/components/ui/button'
import { ArrowDown, ArrowUp } from 'lucide-react'
import { Label } from '@/components/ui/label'
import { DecimalField, SelectField, TextField } from '@/components/ui/fields'
import { t,useUiLocale } from '@/lib/uiText'
import { calculatePricing,currencies,currencyScale,formatScaled,toPricingInput,parsePastedLines,type DraftLine } from './linePricing'

const emptyLine=():DraftLine=>({text:'',quantity:'1',price:'0'})
interface Props{
  prefix:string;lines:DraftLine[];currency:string;pricingLocked:boolean;writable:boolean;showErrors:boolean
  onLines:(lines:DraftLine[])=>void;onCurrency:(currency:string)=>void
}
export function RequestLinesEditor({prefix,lines,currency,pricingLocked,writable,showErrors,onLines,onCurrency}:Props){
  const locale=useUiLocale()
  const [paste,setPaste]=useState(''),[preview,setPreview]=useState<DraftLine[]|null>(null),[pasteInvalid,setPasteInvalid]=useState(false),[pasteOpen,setPasteOpen]=useState(false)
  const pricing=currency?toPricingInput(currency,lines):null
  const totals=pricing?calculatePricing(currency,pricing.lines):null
  const invalidAmounts=showErrors&&Boolean(currency)&&!totals
  const amountErrorId=prefix+'-amount-error'
  const scale=currencyScale(currency)??0
  const separator=locale==='es-ES'?',':'.'
  const format=(value:string)=>formatScaled(value,scale,separator)+' '+currency
  const change=(index:number,field:keyof DraftLine,value:string)=>onLines(lines.map((line,i)=>i===index?{...line,[field]:value}:line))
  function move(index:number,direction:number){
    const target=index+direction
    if(target<0||target>=lines.length)return
    const next=[...lines];[next[index],next[target]]=[next[target],next[index]];onLines(next)
  }
  function keyboard(event:KeyboardEvent<HTMLInputElement>,index:number,field:'line'|'quantity'|'price'){
    if(event.key!=='Enter'&&event.key!=='ArrowUp'&&event.key!=='ArrowDown')return
    if(event.key==='Enter'||event.altKey){
      event.preventDefault()
      const next=index+(event.key==='ArrowUp'||event.shiftKey?-1:1)
      if(next===lines.length&&writable&&lines.length<50){
        onLines([...lines,emptyLine()])
        requestAnimationFrame(()=>document.getElementById(`${prefix}-${field}-${next}`)?.focus())
      }else document.getElementById(`${prefix}-${field}-${next}`)?.focus()
    }
  }
  function makePreview(){
    const result=parsePastedLines(paste,!!currency)
    const valid=result!==null&&lines.length+result.length<=50&&(!currency||toPricingInput(currency,[...lines,...result])!==null)
    setPreview(valid?result:null);setPasteInvalid(!valid)
  }
  const validTexts=lines.length>=1&&lines.length<=50&&lines.every(line=>line.text.trim().length>0&&line.text.length<=200)
  const invalidTexts=showErrors&&!validTexts
  const textErrorId=prefix+'-text-error'
  return <fieldset className="min-w-0 space-y-3 rounded-lg border p-3 sm:p-4">
    <legend className="px-1 text-base font-semibold">{t('labRequests.lines')}</legend>
    {(writable||currency)&&<SelectField id={prefix+'-currency'} label={t('lineEditor.currency')} fieldClassName="min-w-0 sm:max-w-56" className="max-sm:min-h-11"
      value={currency} disabled={!writable||pricingLocked} onChange={event=>{onCurrency(event.target.value);setPreview(null)}}>
      {!pricingLocked&&<option value="">{t('lineEditor.unpriced')}</option>}{currencies.map(code=><option key={code}>{code}</option>)}
    </SelectField>}
    <div className="min-w-0 space-y-3">
      {lines.map((line,index)=>{
        const invalidText = invalidTexts && (!line.text.trim() || line.text.length > 200)
        return <div key={index} className="min-w-0 space-y-3 rounded-lg border bg-card p-3">
          <TextField id={`${prefix}-line-${index}`} label={t('labRequests.line',{number:index+1})} fieldClassName="min-w-0"
            className="max-sm:min-h-11" value={line.text} maxLength={200} aria-invalid={invalidText} aria-describedby={invalidText?textErrorId:undefined}
            onKeyDown={event=>keyboard(event,index,'line')} onChange={event=>change(index,'text',event.target.value)}/>
          {writable&&<div className="flex flex-wrap items-center gap-2">
            <Button type="button" variant="outline" size="icon" className="max-sm:size-11" aria-label={t('lineEditor.moveUp',{number:index+1})} disabled={index===0} onClick={()=>move(index,-1)}><ArrowUp aria-hidden="true" className="size-4"/></Button>
            <Button type="button" variant="outline" size="icon" className="max-sm:size-11" aria-label={t('lineEditor.moveDown',{number:index+1})} disabled={index===lines.length-1} onClick={()=>move(index,1)}><ArrowDown aria-hidden="true" className="size-4"/></Button>
            <Button type="button" variant="outline" size="sm" className="h-auto whitespace-normal max-sm:min-h-11" disabled={lines.length>=50} onClick={()=>onLines([...lines.slice(0,index+1),{...line},...lines.slice(index+1)])}>{t('lineEditor.duplicate',{number:index+1})}</Button>
            <Button type="button" variant="outline" size="sm" className="h-auto whitespace-normal max-sm:min-h-11" disabled={lines.length<=1} onClick={()=>onLines(lines.filter((_,i)=>i!==index))}>{t('labRequests.removeLine',{number:index+1})}</Button>
          </div>}
          {currency&&<div className="grid min-w-0 gap-3 sm:grid-cols-3">
            <DecimalField id={`${prefix}-quantity-${index}`} label={t('lineEditor.quantity',{number:index+1})} fieldClassName="min-w-0"
              className="min-w-0 text-right tabular-nums max-sm:min-h-11" maxLength={23} value={line.quantity} onKeyDown={event=>keyboard(event,index,'quantity')}
              aria-invalid={invalidAmounts} aria-describedby={invalidAmounts?amountErrorId:undefined} onValueChange={value=>change(index,'quantity',value)} />
            <DecimalField id={`${prefix}-price-${index}`} label={t('lineEditor.price',{number:index+1})} fieldClassName="min-w-0"
              className="min-w-0 text-right tabular-nums max-sm:min-h-11" maxLength={23} value={line.price} onKeyDown={event=>keyboard(event,index,'price')}
              aria-invalid={invalidAmounts} aria-describedby={invalidAmounts?amountErrorId:undefined} onValueChange={value=>change(index,'price',value)} />
            <div className="min-w-0 self-end rounded-md bg-muted p-2 text-right">
              <span className="block text-xs text-muted-foreground">{t('lineEditor.lineTotal')}</span>
              <output className="block break-all text-sm font-semibold tabular-nums">{totals?format(totals.lines[index]):'—'}</output>
            </div>
          </div>}
        </div>
      })}
    </div>
    {currency&&<div className="flex min-w-0 flex-wrap items-baseline justify-between gap-2 rounded-lg bg-accent p-3 font-semibold text-accent-foreground">
      <span>{t('lineEditor.total')}</span><output className="min-w-0 break-all text-right tabular-nums" aria-live="polite">{totals?format(totals.total):'—'}</output>
    </div>}
    {invalidTexts&&<p id={textErrorId} role="alert" className="text-sm text-destructive">{t('labRequests.linesInvalid')}</p>}
    {invalidAmounts&&<p id={amountErrorId} role="alert" className="text-sm text-destructive">{t('lineEditor.invalidAmounts')}</p>}
    {writable&&<div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap">
      <Button type="button" variant="outline" className="max-sm:min-h-11" disabled={lines.length>=50} onClick={()=>onLines([...lines,emptyLine()])}>{t('labRequests.addLine')}</Button>
      <Button type="button" variant="outline" className="h-auto whitespace-normal max-sm:min-h-11" onClick={()=>{setPasteOpen(!pasteOpen);setPreview(null);setPasteInvalid(false)}}>{t('lineEditor.paste')}</Button>
    </div>}
    {writable&&pasteOpen&&<div className="min-w-0 space-y-3 rounded-lg bg-muted p-3">
      <Label htmlFor={prefix+'-paste'}>{t(currency?'lineEditor.pastePriced':'lineEditor.pasteText')}</Label>
      <textarea id={prefix+'-paste'} className="min-h-24 w-full resize-y rounded-md border border-input bg-card p-3 text-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2"
        value={paste} maxLength={25000} onChange={event=>{setPaste(event.target.value);setPreview(null);setPasteInvalid(false)}}/>
      <Button type="button" variant="outline" className="h-auto whitespace-normal max-sm:min-h-11" onClick={makePreview}>{t('lineEditor.preview')}</Button>
      {pasteInvalid&&<p role="alert" className="rounded-md bg-destructive-muted p-3 text-sm text-destructive">{t('lineEditor.pasteInvalid')}</p>}
      {preview&&<>
        <ul className="min-w-0 list-disc space-y-1 rounded-md bg-card py-3 pl-7 pr-3 text-sm">{preview.map((line,index)=><li className="break-words tabular-nums" key={index}>{line.text}{currency&&(' · '+line.quantity+' × '+line.price)}</li>)}</ul>
        <Button type="button" className="h-auto whitespace-normal max-sm:min-h-11" disabled={lines.length+preview.length>50} onClick={()=>{if(currency&&!toPricingInput(currency,[...lines,...preview])){setPasteInvalid(true);setPreview(null);return}onLines([...lines,...preview]);setPaste('');setPreview(null);setPasteOpen(false)}}>{t('lineEditor.apply',{count:preview.length})}</Button>
      </>}
    </div>}
  </fieldset>
}
