import { decimalToScaled, maxScaledInteger, parseScaledInteger } from '@/shared/utils/scaledDecimal'
export { decimalToScaled, formatScaled, parseScaledInteger } from '@/shared/utils/scaledDecimal'

export const currencies=['EUR','USD','GBP','JPY','KWD'] as const
export function currencyScale(code:string):number|undefined {
  switch(code){
    case 'EUR':case 'USD':case 'GBP':return 2
    case 'JPY':return 0
    case 'KWD':return 3
  }
}
export function calculatePricing(currency:string,lines:readonly {quantityMilli:string;unitPriceMinor:string}[]):{lines:string[];total:string}|null{
  if(currencyScale(currency)===undefined||lines.length<1||lines.length>50)return null
  const amounts:string[]=[];let total=0n
  for(const line of lines){
    const quantity=parseScaledInteger(line.quantityMilli),price=parseScaledInteger(line.unitPriceMinor)
    if(quantity===null||quantity<=0n||price===null||price<0n)return null
    const amount=(quantity*price+500n)/1000n
    total+=amount
    if(amount>maxScaledInteger||total>maxScaledInteger)return null
    amounts.push(amount.toString())
  }
  return {lines:amounts,total:total.toString()}
}

export interface DraftLine {text:string;quantity:string;price:string}
export function toPricingInput(currency:string,lines:readonly DraftLine[]) {
  const scale=currencyScale(currency)
  if(scale===undefined)return null
  const prices=[]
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
