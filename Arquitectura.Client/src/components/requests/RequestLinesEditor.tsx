import { useState,type KeyboardEvent } from 'react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { t,useUiLocale } from '@/lib/uiText'
import { calculatePricing,currencies,currencyScale,decimalToScaled,formatScaled } from './linePricing'
import type { LabPricingInput } from '@/services/labRequestsApi'

export interface DraftLine {text:string;quantity:string;price:string}
const emptyLine=():DraftLine=>({text:'',quantity:'1',price:'0'})
export function toPricingInput(currency:string,lines:readonly DraftLine[]):LabPricingInput|null {
  const scale=currencyScale(currency)
  if(scale===undefined)return null
  const prices:LabPricingInput['lines']=[]
  for(const line of lines){
    const quantityMilli=decimalToScaled(line.quantity,3),unitPriceMinor=decimalToScaled(line.price,scale)
    if(quantityMilli===null||unitPriceMinor===null)return null
    prices.push({quantityMilli,unitPriceMinor})
  }
  return calculatePricing(currency,prices)?{currency,lines:prices}:null
}
export function parsePastedLines(value:string,priced:boolean):DraftLine[]|null {
  if(value.length>25000)return null
  const rows=value.replace(/\r\n/g,'\n').replace(/\n$/,'').split('\n')
  if(rows.length<1||rows.length>50)return null
  const parsed:DraftLine[]=[]
  for(const row of rows){
    const columns=row.split('\t')
    if(columns.length!==(priced?3:1)||!columns[0].trim()||columns[0].length>200)return null
    parsed.push({text:columns[0],quantity:priced?columns[1]:'1',price:priced?columns[2]:'0'})
  }
  return parsed
}
interface Props{
  prefix:string;lines:DraftLine[];currency:string;pricingLocked:boolean;writable:boolean;showErrors:boolean
  onLines:(lines:DraftLine[])=>void;onCurrency:(currency:string)=>void
}
export function RequestLinesEditor({prefix,lines,currency,pricingLocked,writable,showErrors,onLines,onCurrency}:Props){
  const locale=useUiLocale()
  const [paste,setPaste]=useState(''),[preview,setPreview]=useState<DraftLine[]|null>(null),[pasteInvalid,setPasteInvalid]=useState(false),[pasteOpen,setPasteOpen]=useState(false)
  const pricing=currency?toPricingInput(currency,lines):null
  const totals=pricing?calculatePricing(currency,pricing.lines):null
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
  return <fieldset className="space-y-2 border rounded p-3"><legend className="font-medium px-1">{t('labRequests.lines')}</legend>
    {(writable||currency)&&<div className="flex flex-wrap gap-2 items-center"><label htmlFor={prefix+'-currency'}>{t('lineEditor.currency')}</label>
      <select id={prefix+'-currency'} className="border rounded p-2 bg-background" value={currency} disabled={!writable||pricingLocked}
        onChange={event=>{onCurrency(event.target.value);setPreview(null)}}>
        {!pricingLocked&&<option value="">{t('lineEditor.unpriced')}</option>}{currencies.map(code=><option key={code}>{code}</option>)}
      </select>
    </div>}
    {lines.map((line,index)=><div key={index} className="space-y-1 border-b pb-2">
      <label htmlFor={`${prefix}-line-${index}`} className="text-sm">{t('labRequests.line',{number:index+1})}</label>
      <div className="flex flex-wrap gap-2"><Input id={`${prefix}-line-${index}`} className="flex-1 min-w-40" value={line.text} maxLength={200} aria-invalid={showErrors&&!line.text.trim()} onKeyDown={event=>keyboard(event,index,'line')} onChange={event=>change(index,'text',event.target.value)}/>
      {writable&&<><Button type="button" variant="outline" aria-label={t('lineEditor.moveUp',{number:index+1})} disabled={index===0} onClick={()=>move(index,-1)}>↑</Button>
        <Button type="button" variant="outline" aria-label={t('lineEditor.moveDown',{number:index+1})} disabled={index===lines.length-1} onClick={()=>move(index,1)}>↓</Button>
        <Button type="button" variant="outline" disabled={lines.length>=50} onClick={()=>onLines([...lines.slice(0,index+1),{...line},...lines.slice(index+1)])}>{t('lineEditor.duplicate',{number:index+1})}</Button>
        <Button type="button" variant="outline" disabled={lines.length<=1} onClick={()=>onLines(lines.filter((_,i)=>i!==index))}>{t('labRequests.removeLine',{number:index+1})}</Button></>}
      </div>
      {currency&&<div className="grid gap-2 grid-cols-2 sm:grid-cols-3">
        <div><label htmlFor={`${prefix}-quantity-${index}`}>{t('lineEditor.quantity',{number:index+1})}</label><Input id={`${prefix}-quantity-${index}`} inputMode="decimal" maxLength={23} value={line.quantity} onKeyDown={event=>keyboard(event,index,'quantity')} aria-invalid={showErrors&&!pricing} onChange={event=>change(index,'quantity',event.target.value)}/></div>
        <div><label htmlFor={`${prefix}-price-${index}`}>{t('lineEditor.price',{number:index+1})}</label><Input id={`${prefix}-price-${index}`} inputMode="decimal" maxLength={23} value={line.price} onKeyDown={event=>keyboard(event,index,'price')} aria-invalid={showErrors&&!pricing} onChange={event=>change(index,'price',event.target.value)}/></div>
        <div className="self-end"><span className="block text-sm">{t('lineEditor.lineTotal')}</span><output>{totals?format(totals.lines[index]):'—'}</output></div>
      </div>}
    </div>)}
    {currency&&<div className="font-semibold">{t('lineEditor.total')} <output aria-live="polite">{totals?format(totals.total):'—'}</output></div>}
    {showErrors&&!validTexts&&<p role="alert" className="text-sm text-destructive">{t('labRequests.linesInvalid')}</p>}
    {showErrors&&currency&&!totals&&<p role="alert" className="text-sm text-destructive">{t('lineEditor.invalidAmounts')}</p>}
    {writable&&<div className="flex gap-2"><Button type="button" variant="outline" disabled={lines.length>=50} onClick={()=>onLines([...lines,emptyLine()])}>{t('labRequests.addLine')}</Button>
      <Button type="button" variant="outline" onClick={()=>{setPasteOpen(!pasteOpen);setPreview(null);setPasteInvalid(false)}}>{t('lineEditor.paste')}</Button></div>}
    {writable&&pasteOpen&&<div className="space-y-2 border rounded p-2"><label htmlFor={prefix+'-paste'}>{t(currency?'lineEditor.pastePriced':'lineEditor.pasteText')}</label>
      <textarea id={prefix+'-paste'} className="w-full border rounded p-2 bg-background" value={paste} maxLength={25000} onChange={event=>{setPaste(event.target.value);setPreview(null);setPasteInvalid(false)}}/>
      <Button type="button" variant="outline" onClick={makePreview}>{t('lineEditor.preview')}</Button>
      {pasteInvalid&&<p role="alert">{t('lineEditor.pasteInvalid')}</p>}
      {preview&&<><ul className="list-disc pl-5">{preview.map((line,index)=><li key={index}>{line.text}{currency&&(' · '+line.quantity+' × '+line.price)}</li>)}</ul>
        <Button type="button" disabled={lines.length+preview.length>50} onClick={()=>{if(currency&&!toPricingInput(currency,[...lines,...preview])){setPasteInvalid(true);setPreview(null);return}onLines([...lines,...preview]);setPaste('');setPreview(null);setPasteOpen(false)}}>{t('lineEditor.apply',{count:preview.length})}</Button></>}
    </div>}
  </fieldset>
}
