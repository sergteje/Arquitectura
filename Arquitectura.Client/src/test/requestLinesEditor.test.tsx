import {act,cleanup,fireEvent,render,screen} from '@testing-library/react'
import {afterEach,describe,expect,it} from 'vitest'
import {useState} from 'react'
import {RequestLinesEditor} from '@/components/requests/RequestLinesEditor'
import {CustomValueFields,type CustomDraft} from '@/components/requests/CustomValueFields'
import {setUiLocale} from '@/lib/uiText'
import {calculatePricing,decimalToScaled,parseScaledInteger,parsePastedLines,toPricingInput,type DraftLine} from '@/components/requests/linePricing'

afterEach(()=>{cleanup();setUiLocale('es-ES')})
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
  it('reuses an exact decimal draft without sharing the two owners’ validation or losing keyboard navigation',()=>{
    setUiLocale('es-ES')
    function Fixture(){
      const [lines,setLines]=useState<DraftLine[]>([
        {text:'First',quantity:'1',price:'0'},
        {text:'Second',quantity:'1',price:'0'},
      ])
      const [currency,setCurrency]=useState('EUR')
      const [values,setValues]=useState<CustomDraft>({'1':null})
      return <>
        <RequestLinesEditor prefix="exact" lines={lines} currency={currency} pricingLocked={false}
          writable showErrors onLines={setLines} onCurrency={setCurrency}/>
        <CustomValueFields schema={{schemaVersion:'0000000000000001',fields:[
          {fieldId:'1',label:'Campo decimal',type:'decimal',required:false,options:[]},
        ]}} values={values} onChange={(id,value)=>setValues(items=>({...items,[id]:value}))}
          disabled={false} showErrors/>
      </>
    }
    render(<Fixture/>)
    const price=screen.getByLabelText('Precio unitario línea 1')
    const quantity=screen.getByLabelText('Cantidad línea 1')
    const custom=screen.getByLabelText('Campo decimal')
    expect(price).toHaveAttribute('type','text')
    expect(custom).toHaveAttribute('inputmode','decimal')
    expect(price).toHaveAttribute('maxlength','23')
    expect(custom).toHaveAttribute('maxlength','20')

    // Scale 2 may exceed JS safe integer, but no field converts the draft to a number.
    fireEvent.change(price,{target:{value:'90071992547409,93'}})
    expect(price).toHaveValue('90071992547409,93')
    expect(price).toHaveAttribute('aria-invalid','false')
    expect(screen.getAllByText('90071992547409,93 EUR',{exact:true})).toHaveLength(2)
    fireEvent.change(custom,{target:{value:'90071992547409,93'}})
    expect(custom).toHaveValue('90071992547409,93')
    expect(custom).toHaveAttribute('aria-invalid','true')
    fireEvent.change(custom,{target:{value:'99999999999999.9999'}})
    expect(custom).toHaveValue('99999999999999.9999')
    expect(custom).toHaveAttribute('aria-invalid','false')
    expect(custom).toHaveAccessibleDescription('Usa punto decimal y hasta cuatro decimales.')

    // Invalid/empty partial drafts remain visible; one group alert describes both amounts.
    fireEvent.change(price,{target:{value:''}})
    expect(price).toHaveValue('')
    expect(quantity).toHaveAttribute('aria-invalid','true')
    expect(price).toHaveAccessibleDescription(/Cantidad positiva, precio no negativo/)
    expect(quantity).toHaveAccessibleDescription(/Cantidad positiva, precio no negativo/)
    expect(screen.getAllByRole('alert')).toHaveLength(1)

    const currency=screen.getByLabelText('Moneda')
    fireEvent.change(currency,{target:{value:'KWD'}})
    fireEvent.change(price,{target:{value:'1.125'}})
    expect(price).toHaveAttribute('aria-invalid','false')
    expect(price).not.toHaveAttribute('aria-describedby')
    fireEvent.change(currency,{target:{value:'JPY'}})
    expect(price).toHaveValue('1.125')
    expect(price).toHaveAttribute('aria-invalid','true')
    fireEvent.change(price,{target:{value:'1'}})
    expect(price).toHaveAttribute('aria-invalid','false')
    fireEvent.keyDown(price,{key:'ArrowDown',altKey:true})
    expect(screen.getByLabelText('Precio unitario línea 2')).toHaveFocus()

    act(()=>setUiLocale('en-US'))
    expect(price).toHaveValue('1')
    expect(custom).toHaveAccessibleDescription(/decimal/i)
    fireEvent.change(custom,{target:{value:''}})
    expect(custom).toHaveValue('')
    expect(custom).toHaveAttribute('aria-invalid','false')
  })

})
