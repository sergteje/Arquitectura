import {cleanup,fireEvent,render,screen} from '@testing-library/react'
import {afterEach,describe,expect,it} from 'vitest'
import {useState} from 'react'
import {RequestLinesEditor} from '@/components/requests/RequestLinesEditor'
import {calculatePricing,decimalToScaled,parseScaledInteger,parsePastedLines,toPricingInput,type DraftLine} from '@/components/requests/linePricing'

afterEach(cleanup)
describe('exact pricing and line editor',()=>{
  it('keeps canonical strings beyond JS safe integer, rounds ties, and detects overflow',()=>{
    expect(decimalToScaled('90071992547409,93',2)).toBe('9007199254740993')
    expect(decimalToScaled('1.001',2)).toBeNull()
    expect(parseScaledInteger('1\n')).toBeNull()
    expect(calculatePricing('EUR',[{quantityMilli:'1250',unitPriceMinor:'799'},{quantityMilli:'500',unitPriceMinor:'1'}])).toEqual({lines:['999','1'],total:'1000'})
    expect(calculatePricing('EUR',[{quantityMilli:'9223372036854775807',unitPriceMinor:'9223372036854775807'}])).toBeNull()
    expect(calculatePricing('EUR',[{quantityMilli:'1000',unitPriceMinor:'9223372036854775807'},{quantityMilli:'1000',unitPriceMinor:'1'}])).toBeNull()
    expect(toPricingInput('JPY',[{text:'A',quantity:'1',price:'12.3'}])).toBeNull()
  })
  it('validates TSV shape and number of rows before preview',()=>{
    expect(parsePastedLines('A\t1,25\t7,99\r\nB\t0,5\t0,01\r\n',true)).toEqual([{text:'A',quantity:'1,25',price:'7,99'},{text:'B',quantity:'0,5',price:'0,01'}])
    expect(parsePastedLines('A\t1',true)).toBeNull()
    expect(parsePastedLines(Array(51).fill('X').join('\n'),false)).toBeNull()
  })
  it('previews paste before mutation, recomputes exact totals, duplicates and moves rows',()=>{
    function Fixture(){
      const [lines,setLines]=useState<DraftLine[]>([{text:'Original',quantity:'1',price:'1'}])
      const [currency,setCurrency]=useState('EUR')
      return <RequestLinesEditor prefix="fixture" lines={lines} currency={currency} pricingLocked={false} writable showErrors onLines={setLines} onCurrency={setCurrency}/>
    }
    render(<Fixture/>)
    fireEvent.click(screen.getByRole('button',{name:'Pegar líneas desde Excel'}))
    fireEvent.change(screen.getByLabelText(/Pega descripción/),{target:{value:'Excel row\t1,25\t7,99'}})
    fireEvent.click(screen.getByRole('button',{name:'Vista previa del pegado'}))
    expect(screen.queryByLabelText('Línea 2')).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button',{name:'Añadir 1 líneas revisadas'}))
    expect(screen.getByLabelText('Línea 2')).toHaveValue('Excel row')
    expect(screen.getByText('10,99 EUR')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button',{name:'Duplicar línea 2'}))
    expect(screen.getByLabelText('Línea 3')).toHaveValue('Excel row')
    fireEvent.click(screen.getByRole('button',{name:'Subir línea 2'}))
    expect(screen.getByLabelText('Línea 1')).toHaveValue('Excel row')
  })
})
