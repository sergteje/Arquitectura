import type { LabPricingInput } from '@/services/labRequestsApi'
export const currencies=['EUR','USD','GBP','JPY','KWD'] as const
const max=9223372036854775807n
const min=-9223372036854775808n
export function currencyScale(code:string):number|undefined {
  switch(code){
    case 'EUR':case 'USD':case 'GBP':return 2
    case 'JPY':return 0
    case 'KWD':return 3
  }
}
export function parseScaledInteger(value:unknown):bigint|null{
  if(typeof value!=='string'||value.length>20||!/^(?:0|-?[1-9]\d*)$/.test(value))return null
  const number=BigInt(value)
  return number>=min&&number<=max&&number.toString()===value?number:null
}
/** Parse human decimal text exactly, accepting point or comma as decimal separator, never grouping. */
export function decimalToScaled(value:string,scale:number):string|null{
  if(value.length>23||value.trim()!==value||!/^\d+(?:[.,]\d+)?$/.test(value))return null
  const [whole,fraction='']=value.split(/[.,]/)
  if(fraction.length>scale)return null
  const scaled=(BigInt(whole)*(10n**BigInt(scale))+BigInt(fraction.padEnd(scale,'0')||'0')).toString()
  return parseScaledInteger(scaled)===null?null:scaled
}
export function formatScaled(value:string,scale:number,separator='.'):string{
  const negative=value.startsWith('-')
  const digits=(negative?value.slice(1):value).padStart(scale+1,'0')
  return (negative?'-':'')+(scale?digits.slice(0,-scale)+separator+digits.slice(-scale):digits)
}
export function calculatePricing(currency:string,lines:readonly {quantityMilli:string;unitPriceMinor:string}[]):{lines:string[];total:string}|null{
  if(currencyScale(currency)===undefined||lines.length<1||lines.length>50)return null
  const amounts:string[]=[];let total=0n
  for(const line of lines){
    const quantity=parseScaledInteger(line.quantityMilli),price=parseScaledInteger(line.unitPriceMinor)
    if(quantity===null||quantity<=0n||price===null||price<0n)return null
    const amount=(quantity*price+500n)/1000n
    total+=amount
    if(amount>max||total>max)return null
    amounts.push(amount.toString())
  }
  return {lines:amounts,total:total.toString()}
}

export interface DraftLine {text:string;quantity:string;price:string}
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
