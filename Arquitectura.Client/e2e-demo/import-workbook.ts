import { mkdirSync, writeFileSync } from 'node:fs'
import { execFileSync } from 'node:child_process'
import { join } from 'node:path'

// A minimal real XLSX including inline strings and explicit coordinates. Only sample input is generated.
export function importWorkbook(directory:string,subject:string):Buffer {
  mkdirSync(join(directory,'_rels'),{recursive:true})
  mkdirSync(join(directory,'xl','_rels'),{recursive:true})
  mkdirSync(join(directory,'xl','worksheets'),{recursive:true})
  const files:Record<string,string>={
    '[Content_Types].xml':'<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>',
    '_rels/.rels':'<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>',
    'xl/workbook.xml':'<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Solicitudes" sheetId="1" r:id="rId1"/></sheets></workbook>',
    'xl/_rels/workbook.xml.rels':'<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>',
    'xl/worksheets/sheet1.xml':`<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><dimension ref="A1:C2"/><sheetData>${[['Subject','Notes','Line'],[subject,'Nota desde Excel','Línea desde Excel']].map((row,i)=>`<row r="${i+1}">${row.map((value,j)=>`<c r="${'ABC'[j]}${i+1}" t="inlineStr"><is><t>${value.replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;')}</t></is></c>`).join('')}</row>`).join('')}</sheetData></worksheet>`
  }
  for(const [name,content] of Object.entries(files))writeFileSync(join(directory,name),content)
  return execFileSync('zip',['-q','-','[Content_Types].xml','_rels/.rels','xl/workbook.xml','xl/_rels/workbook.xml.rels','xl/worksheets/sheet1.xml'],{cwd:directory})
}
