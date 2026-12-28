export const maxScaledInteger=9223372036854775807n
const min=-9223372036854775808n
export function parseScaledInteger(value:unknown):bigint|null{
  if(typeof value!=='string'||value.length>20||!/^(?:0|-?[1-9]\d*)$/.test(value))return null
  const number=BigInt(value)
  return number>=min&&number<=maxScaledInteger&&number.toString()===value?number:null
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
