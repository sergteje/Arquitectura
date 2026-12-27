import { expect, type Locator, type Page } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import {randomUUID} from 'node:crypto'
import { goModule,fixtureEnabled,login,register,sql} from '../e2e/fixtures/organizationFixture'

test.use({trace:'off',screenshot:'off',video:'off'})

async function expectResponsiveDialog(page:Page,dialog:Locator){
  const previous=page.viewportSize()
  if(!previous)throw new Error('Expected measurable viewport')
  try{
    for(const viewport of [{width:390,height:844},{width:768,height:1024},{width:1440,height:900}]){
      await page.setViewportSize(viewport)
      await expect(dialog).toBeVisible()
      await expect.poll(async()=>{
        const box=await dialog.boundingBox()
        return !!box&&box.x>=0&&box.y>=0&&box.x+box.width<=viewport.width+1&&box.y+box.height<=viewport.height+1
          &&await dialog.evaluate(element=>element.scrollWidth<=element.clientWidth+1)
          &&await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth)
      },{message:'Request dialog fits '+viewport.width}).toBe(true)
      await expect(dialog).toHaveCSS('overflow-y','auto')
    }
  }finally{await page.setViewportSize(previous)}
}
test('real scoped master/detail saves typed custom fields, protects dirty drafts and isolates schema',async({page})=>{
  test.skip(!fixtureEnabled,'Requires disposable Integration SQL service');test.setTimeout(900_000)
  const member=await register();const administrator=await register();const tag=randomUUID().replaceAll('-','')
  const north=(9007199254740993n+BigInt('0x'+tag.slice(0,8))*3n).toString();const south=(BigInt(north)+1n).toString();const ids=`${north},${south}`
  const labels={text:`Text-${tag.slice(0,8)}`,decimal:`Decimal-${tag.slice(0,8)}`,boolean:`Boolean-${tag.slice(0,8)}`,date:`Date-${tag.slice(0,8)}`,enum:`Enum-${tag.slice(0,8)}`}
  const subject=`Master detail ${tag}`;const updated=`Updated ${tag}`;const own=`South fixture ${tag}`
  try{
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations(Id,Name,IsActive) VALUES (${north},N'Editor-North-${tag}',1),(${south},N'Editor-South-${tag}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES (${north},${member.id},1),(${south},${member.id},1),(${north},${administrator.id},1),(${south},${administrator.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES (${north},N'Editor member'),(${south},N'Editor member'),(${north},N'Editor admin'),(${south},N'Editor admin');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
      SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('requests.read'),('requests.write'),('requests.notes.read'),('requests.customFields.manage'),('requests.audit.read')) c(Code) WHERE r.OrganizationId=${north} AND r.Name=N'Editor member';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT OrganizationId,RoleId,'requests.read.own' FROM dbo.OrganizationRoles WHERE OrganizationId=${south} AND Name=N'Editor member';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
      SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('organizations.members.manage'),('organizations.roles.manage')) c(Code) WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Editor admin';
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) SELECT OrganizationId,CASE WHEN Name=N'Editor admin' THEN ${administrator.id} ELSE ${member.id} END,RoleId FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      INSERT dbo.LabRequests(OrganizationId,Subject,Notes,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc) VALUES (${south},N'${own}',N'Not authorized','draft',${member.id},${member.id},SYSUTCDATETIME(),SYSUTCDATETIME());
      INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,Text) SELECT OrganizationId,RequestId,1,N'South line' FROM dbo.LabRequests WHERE OrganizationId=${south} AND Subject=N'${own}';
      COMMIT TRANSACTION;`)
    await scene(page,"07 · Solicitudes: empresa y edición autorizada");
    await login(page,member)
    const selector=page.getByRole('combobox',{name:'Empresa',exact:true});await expect(selector.locator(`option[value="${north}"]`)).toHaveCount(1);await selector.selectOption(north)
    await goModule(page, `/organizations/${north}/requests`)
    const configure=page.getByRole('button',{name:'Configurar campos personalizados',exact:true});await expect(configure).toBeVisible()
    await scene(page,"07 · Campos personalizados: texto, decimal, booleano, fecha y opciones");
    for(const [type,label] of Object.entries(labels)){
      await configure.click();const dialog=page.getByRole('dialog',{name:'Configurar campos personalizados',exact:true})
      if(type==='text'){
        await dialog.getByRole('button',{name:'Guardar',exact:true}).click()
        await expect(dialog.getByLabel('Etiqueta del campo')).toHaveAccessibleDescription('Introduce una etiqueta de 1 a 120 caracteres.')
      }
      await dialog.getByLabel('Etiqueta del campo').fill(label);await dialog.getByLabel('Tipo del campo').selectOption(type);await dialog.getByLabel('Campo obligatorio').check()
      if(type==='enum'){
        await dialog.getByRole('button',{name:'Añadir opción'}).click()
        await dialog.getByLabel('Código de opción 1').fill('approved')
        await dialog.getByLabel('Etiqueta de opción 1').fill('Approved literal')
        await scene(page, "Editor adaptable · datos y borrador permanecen intactos")
        await expectResponsiveDialog(page,dialog)
        await expect(dialog.getByLabel('Código de opción 1')).toHaveValue('approved')
        await expect(dialog.getByLabel('Etiqueta de opción 1')).toHaveValue('Approved literal')
      }
      await dialog.getByRole('button',{name:'Guardar',exact:true}).click();await expect(dialog).toHaveCount(0)
    }
    await scene(page,"07 · Crear solicitud y validar campos obligatorios");
    await page.getByRole('button',{name:'Nueva solicitud',exact:true}).click();let dialog=page.getByRole('dialog',{name:'Nueva solicitud',exact:true})
    await dialog.getByLabel('Asunto').fill(subject);await dialog.getByLabel('Notas').fill('Private lab note');await dialog.getByLabel('Línea 1',{exact:true}).fill('First line')
    await scene(page,"07 · Precio y cantidad exactos: importe en EUR");
    await dialog.getByLabel('Moneda',{exact:true}).selectOption('EUR');await dialog.getByLabel('Cantidad línea 1',{exact:true}).fill('1,25');await dialog.getByLabel('Precio unitario línea 1',{exact:true}).fill('7,99');await expect(dialog.getByText('9,99 EUR',{exact:true})).toHaveCount(2)
    await scene(page,'07 · Editor de líneas: duplicar, ordenar, quitar y navegar con teclado')
    await dialog.getByRole('button',{name:'Duplicar línea 1',exact:true}).click()
    await expect(dialog.getByLabel('Línea 2',{exact:true})).toHaveValue('First line')
    await expect(dialog.getByText('19,98 EUR',{exact:true})).toBeVisible()
    await dialog.getByLabel('Línea 2',{exact:true}).fill('Duplicated preview')
    await dialog.getByRole('button',{name:'Subir línea 2',exact:true}).click()
    await expect(dialog.getByLabel('Línea 1',{exact:true})).toHaveValue('Duplicated preview')
    await expect(dialog.getByLabel('Línea 2',{exact:true})).toHaveValue('First line')
    await dialog.getByRole('button',{name:'Bajar línea 1',exact:true}).click()
    await expect(dialog.getByLabel('Línea 1',{exact:true})).toHaveValue('First line')
    await dialog.getByRole('button',{name:'Quitar línea 2',exact:true}).click()
    await dialog.getByLabel('Línea 1',{exact:true}).press('Enter')
    await expect(dialog.getByLabel('Línea 2',{exact:true})).toBeFocused()
    await dialog.getByLabel('Línea 2',{exact:true}).fill('Temporary keyboard line')
    await dialog.getByLabel('Línea 2',{exact:true}).press('Shift+Enter')
    await expect(dialog.getByLabel('Línea 1',{exact:true})).toBeFocused()
    await dialog.getByRole('button',{name:'Quitar línea 2',exact:true}).click()
    await expect(dialog.getByText('9,99 EUR',{exact:true})).toHaveCount(2)
    await scene(page,'07 · Excel: un pegado inválido nunca añade líneas')
    await dialog.getByRole('button',{name:'Pegar líneas desde Excel'}).click()
    await dialog.getByLabel(/Pega descripción/).fill('Invalid row\tbad\t9,00')
    await dialog.getByRole('button',{name:'Vista previa del pegado'}).click()
    await expect(dialog.getByText('Filas o valores incorrectos o límite de 50 líneas superado.')).toBeVisible()
    await expect(dialog.getByLabel('Línea 2',{exact:true})).toHaveCount(0)
    await dialog.getByRole('button',{name:'Pegar líneas desde Excel'}).click()

    await scene(page, "Campos requeridos · error asociado y corrección")
    const lineField=dialog.getByLabel('Línea 1',{exact:true})
    await lineField.fill('')
    await dialog.getByRole('button',{name:'Guardar',exact:true}).click();await expect(dialog.getByText('El valor no cumple la configuración del campo.')).toHaveCount(5)
    await expect(lineField).toHaveAttribute('aria-invalid','true')
    await expect(lineField).toHaveAccessibleDescription(/.+/)
    await lineField.fill('First line')
    await expect(lineField).toHaveAttribute('aria-invalid','false')
    await expect(lineField).not.toHaveAttribute('aria-describedby',/.+/)
    const decimalField=dialog.getByLabel(`${labels.decimal} *`,{exact:true})
    await expect(decimalField).toHaveAttribute('aria-invalid','true')
    await expect(decimalField).toHaveAccessibleDescription('Usa punto decimal y hasta cuatro decimales. El valor no cumple la configuración del campo.')
    await scene(page, "Decimal monetario exacto · el tercer decimal no es válido")
    const priceField=dialog.getByLabel('Precio unitario línea 1',{exact:true})
    await priceField.fill('7,999')
    await expect(priceField).toHaveAttribute('aria-invalid','true')
    await expect(priceField).toHaveAccessibleDescription(/Cantidad positiva, precio no negativo/)
    await priceField.fill('7,99')
    await expect(priceField).toHaveAttribute('aria-invalid','false')
    await expect(priceField).not.toHaveAttribute('aria-describedby',/.+/)
    await dialog.getByLabel(`${labels.text} *`,{exact:true}).fill('Literal value');await dialog.getByLabel(`${labels.decimal} *`,{exact:true}).fill('99999999999999.9999');await dialog.getByLabel(`${labels.boolean} *`,{exact:true}).selectOption('false');await dialog.getByLabel(`${labels.date} *`,{exact:true}).fill('2028-02-29');await dialog.getByLabel(`${labels.enum} *`,{exact:true}).selectOption('approved')
    await expect(decimalField).toHaveAttribute('aria-invalid','false')
    await expect(decimalField).toHaveAccessibleDescription('Usa punto decimal y hasta cuatro decimales.')
    await expectResponsiveDialog(page,dialog)
    await expect(dialog.getByLabel('Asunto')).toHaveValue(subject)
    await expect(dialog.getByLabel('Moneda',{exact:true})).toHaveValue('EUR')
    await expect(dialog.getByLabel('Cantidad línea 1',{exact:true})).toHaveValue('1,25')
    await expect(priceField).toHaveValue('7,99')
    await expect(decimalField).toHaveValue('99999999999999.9999')
    await expect(dialog.getByLabel(`${labels.boolean} *`,{exact:true})).toHaveValue('false')
    await expect(dialog.getByLabel(`${labels.date} *`,{exact:true})).toHaveValue('2028-02-29')
    await expect(dialog.getByText('9,99 EUR',{exact:true})).toHaveCount(2)
    await dialog.getByRole('button',{name:'Guardar',exact:true}).click();await expect(dialog).toHaveCount(0)
    const grid=page.getByRole('region',{name:'Solicitudes de laboratorio',exact:true});const row=grid.getByRole('row').filter({hasText:subject});await expect(row).toHaveCount(1)
    await row.getByRole('button',{name:/Abrir solicitud /}).click();dialog=page.getByRole('dialog',{name:'Detalle de solicitud',exact:true});await expect(dialog.getByLabel(`${labels.decimal} *`,{exact:true})).toHaveValue('99999999999999.9999');await expect(dialog.getByLabel(`${labels.boolean} *`,{exact:true})).toHaveValue('false')
    await scene(page,"07 · Proteger borrador y cambios pendientes");
    await dialog.getByLabel('Asunto').fill('Discard draft');await page.keyboard.press('Escape');const confirm=page.getByRole('alertdialog');await expect(confirm).toBeVisible();await confirm.getByRole('button',{name:'Seguir editando'}).click();await expect(confirm).toHaveCount(0)
    // Wait until the confirmation is removed and focus has returned to the editor
    // before replacing the draft value. Check the exact input before persisting it.
    const subjectInput=dialog.getByLabel('Asunto');await expect(subjectInput).toHaveValue('Discard draft')
    await subjectInput.click();await expect(subjectInput).toBeFocused();await subjectInput.selectText()
    await scene(page,"07 · Pegar líneas desde Excel: vista previa, cálculo y confirmación");
    await subjectInput.fill(updated);await expect(subjectInput).toHaveValue(updated);await dialog.getByRole('button',{name:'Pegar líneas desde Excel'}).click();await dialog.getByLabel(/Pega descripción/).fill('Second line\t0,5\t0,01');await dialog.getByRole('button',{name:'Vista previa del pegado'}).click();await expect(dialog.getByLabel('Línea 2',{exact:true})).toHaveCount(0);await dialog.getByRole('button',{name:'Añadir 1 líneas revisadas'}).click();await expect(dialog.getByText('10,00 EUR',{exact:true})).toBeVisible();await dialog.getByRole('button',{name:'Guardar',exact:true}).click();await expect(dialog).toHaveCount(0);await expect(confirm).toHaveCount(0);await expect(grid.getByText(updated,{exact:true})).toBeVisible()
    await scene(page,"03 · Pestañas: reabrir una solicitud guardada");
    const recordTabs=page.getByRole('navigation',{name:'Documentos abiertos',exact:true})
    await expect(recordTabs.getByRole('button',{name:/^Solicitud #/})).toHaveCount(1)
    await recordTabs.getByRole('button',{name:/^Solicitud #/}).click()
    dialog=page.getByRole('dialog',{name:'Detalle de solicitud',exact:true})
    await expect(dialog.getByLabel('Asunto')).toHaveValue(updated)
    await dialog.getByRole('button',{name:'Cancelar',exact:true}).click()
    await expect(dialog).toHaveCount(0)

    // Two opened document identities, both revalidated by the real API.
    await scene(page,"03 · Dos documentos: apertura independiente");
    const firstTabName=await recordTabs.getByRole('button',{name:/^Solicitud #/}).innerText()
    const another=`Second document ${tag}`
    await page.getByRole('button',{name:'Nueva solicitud',exact:true}).click()
    const createDialog=page.getByRole('dialog',{name:'Nueva solicitud',exact:true})
    await createDialog.getByLabel('Asunto').fill(another)
    await createDialog.getByLabel('Línea 1',{exact:true}).fill('Another line')
    await createDialog.getByLabel(`${labels.text} *`,{exact:true}).fill('Other value')
    await createDialog.getByLabel(`${labels.decimal} *`,{exact:true}).fill('1.0000')
    await createDialog.getByLabel(`${labels.boolean} *`,{exact:true}).selectOption('true')
    await createDialog.getByLabel(`${labels.date} *`,{exact:true}).fill('2028-03-01')
    await createDialog.getByLabel(`${labels.enum} *`,{exact:true}).selectOption('approved')
    await createDialog.getByRole('button',{name:'Guardar',exact:true}).click()
    await expect(createDialog).toHaveCount(0)
    await grid.getByRole('row').filter({hasText:another}).getByRole('button',{name:/Abrir solicitud /}).click()
    dialog=page.getByRole('dialog',{name:'Detalle de solicitud',exact:true})
    await expect(dialog.getByLabel('Asunto')).toHaveValue(another)
    const dialogTabs=dialog.getByRole('navigation',{name:'Documentos abiertos',exact:true})
    await expect(dialogTabs.getByRole('button',{name:/^Solicitud #/})).toHaveCount(2)
    await scene(page,"03 · Cambiar de documento: conservar o descartar cambios");
    await dialog.getByLabel('Asunto').fill('Unsaved second document')
    await dialogTabs.getByRole('button',{name:firstTabName,exact:true}).click()
    await expect(confirm).toBeVisible()
    await confirm.getByRole('button',{name:'Seguir editando'}).click()
    await expect(dialog.getByLabel('Asunto')).toHaveValue('Unsaved second document')
    await dialogTabs.getByRole('button',{name:firstTabName,exact:true}).click()
    await confirm.getByRole('button',{name:'Descartar cambios'}).click()
    await expect(dialog.getByLabel('Asunto')).toHaveValue(updated)
    await dialog.getByRole('button',{name:'Cancelar',exact:true}).click()
    await expect(dialog).toHaveCount(0)
    await expect(recordTabs.getByRole('button',{name:/^Solicitud #/})).toHaveCount(2)
    await grid.getByRole('row').filter({hasText:updated}).getByRole('button',{name:/Abrir solicitud /}).click();dialog=page.getByRole('dialog',{name:'Detalle de solicitud',exact:true});await expect(dialog.getByLabel('Línea 2',{exact:true})).toHaveValue('Second line');await expect(dialog.getByLabel('Cantidad línea 2',{exact:true})).toHaveValue('0.500');await expect(dialog.getByText('10,00 EUR',{exact:true})).toBeVisible();await expect(dialog.getByLabel(`${labels.text} *`,{exact:true})).toHaveValue('Literal value');await dialog.getByRole('button',{name:'Cancelar',exact:true}).click();await expect(dialog).toHaveCount(0)
    await scene(page,"09 · Auditoría: consultar cambios y filtrar por acción");
    await goModule(page, `/organizations/${north}/audit`)
    const audit=page.getByRole('region',{name:'Centro de auditoría'});await expect(audit).toBeVisible()
    await expect(audit.getByRole('row').filter({hasText:'Actualización'})).toHaveCount(1)
    await audit.getByRole('combobox',{name:'Acción',exact:true}).selectOption('updated');await audit.getByRole('button',{name:'Aplicar filtros'}).click()
    await expect(audit.getByRole('row').filter({hasText:'Actualización'})).toHaveCount(1)
    await expect(audit.getByText('Líneas: 1',{exact:true})).toBeVisible()
    await expect(audit.getByText('Líneas: 2',{exact:true})).toBeVisible()
    await expect(audit.getByText('Private lab note')).toHaveCount(0)
    await scene(page,"02 · Cambio de empresa: pestañas aisladas y campo Notas restringido");
    await selector.selectOption(south);await goModule(page, `/organizations/${south}/requests`);await expect(grid.getByText(own,{exact:true})).toBeVisible();await expect(recordTabs).toHaveCount(0);await expect(grid.getByText(updated,{exact:true})).toHaveCount(0);await expect(configure).toHaveCount(0);await expect(audit).toHaveCount(0);await expect(page.getByRole('button',{name:'Nueva solicitud',exact:true})).toHaveCount(0)
    await grid.getByRole('row').filter({hasText:own}).getByRole('button',{name:/Abrir solicitud /}).click();dialog=page.getByRole('dialog',{name:'Detalle de solicitud',exact:true});await expect(dialog.getByLabel('Asunto')).toHaveValue(own);await expect(dialog.getByLabel('Asunto')).toBeDisabled();await expect(dialog.getByLabel('Notas')).toHaveCount(0);await expect(dialog.getByLabel(`${labels.text} *`,{exact:true})).toHaveCount(0);await expect(dialog.getByRole('button',{name:'Guardar',exact:true})).toHaveCount(0)
  }finally{
    // Disposable rows only; these scoped tables own no production or user data.
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.UserTableViews WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTablePreferencesHistory WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTablePreferences WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCustomValues WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCustomOptions WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCustomFields WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCustomSchemas WHERE OrganizationId IN (${ids});
      IF OBJECT_ID(N'dbo.OrganizationNotifications',N'U') IS NOT NULL DELETE dbo.OrganizationNotifications WHERE OrganizationId IN (${ids});
      IF OBJECT_ID(N'dbo.OrganizationNotificationReceipts',N'U') IS NOT NULL DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId IN (${ids});
      IF OBJECT_ID(N'dbo.LabRequestOutboxReceipts',N'U') IS NOT NULL DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId IN (${ids});
      IF OBJECT_ID(N'dbo.LabRequestOutbox',N'U') IS NOT NULL DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId IN (${ids});
      IF OBJECT_ID(N'dbo.LabRequestAudit',N'U') IS NOT NULL DELETE dbo.LabRequestAudit WHERE OrganizationId IN (${ids});
      IF OBJECT_ID(N'dbo.LabRequestCommandReceipts',N'U') IS NOT NULL DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestLines WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequests WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRbacAudit WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMemberships WHERE OrganizationId IN (${ids});
      DELETE dbo.Organizations WHERE Id IN (${ids});
      COMMIT TRANSACTION;`)
  }
})
