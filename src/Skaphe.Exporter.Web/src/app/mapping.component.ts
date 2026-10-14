import { Component, Input } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';

type Row = { key: string; mode: string; value: string };
@Component({
  selector: 'app-mapping', standalone: true, imports: [CommonModule, FormsModule],
  templateUrl: './mapping.component.html',
  styles: [`:host{display:block}section{background:white;padding:24px;border-radius:16px;margin-bottom:18px}.grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px}label{display:grid;gap:6px;font-size:13px}input,select,textarea,button{font:inherit;padding:10px;border:1px solid #d9dee7;border-radius:8px;box-sizing:border-box}textarea{width:100%;font-family:monospace}button{cursor:pointer;background:#f4f6f9}.row{display:grid;grid-template-columns:1fr 1fr 2fr auto;gap:10px;margin:10px 0}.actions{display:flex;gap:12px;margin:16px 0;flex-wrap:wrap}.error{color:#b13e3e}@media(max-width:720px){.grid,.row{grid-template-columns:1fr}}`]
})
export class MappingComponent {
  @Input() projects: any[] = [];
  projectId = ''; projectName = ''; schema = 'public'; view = 'vw_exportacion_documentos';
  batch = 'nombre_exportacion'; order = 'pag_ini'; source = 'ruta_proyecto';
  record = 'tipo_documento'; start = 'pag_ini'; end = 'pag_fin';
  notice = ''; error = '';
  groups: { name: string; rows: Row[] }[] = [
    { name: 'Metadata del expediente', rows: [{key:'TIPO_DOCUMENTAL',mode:'field',value:'tipo_documento'},{key:'EXPEDIENTE',mode:'field',value:'nombre_exportacion'}] },
    { name: 'Propiedades nativas del PDF', rows: [{key:'title',mode:'field',value:'tipo_documento'},{key:'author',mode:'constant',value:'Skaphe'},{key:'subject',mode:'constant',value:'Documentos de hoja de vida'},{key:'keywords',mode:'fields',value:'nombre_exportacion, tipo_documento'},{key:'creator',mode:'constant',value:'Skaphe Document Exporter'},{key:'producer',mode:'constant',value:'Skaphe Document Exporter'}] },
    { name: 'Propiedades adicionales del PDF', rows: [{key:'Expediente',mode:'field',value:'nombre_exportacion'},{key:'TipoDocumental',mode:'field',value:'tipo_documento'},{key:'PaginaInicial',mode:'text',value:'pag_ini'},{key:'PaginaFinal',mode:'text',value:'pag_fin'},{key:'SistemaOrigen',mode:'constant',value:'Skaphe'}] }
  ];
  get sql(): string {
    if (!this.projectId) return '';
    const project = { name: this.projectName.trim() };
    const field = (name: string) => ({$field:name.trim()});
    const resolve = (rows: Row[]) => Object.fromEntries(rows.map(r => [r.key.trim(), r.mode === 'constant' ? r.value : r.mode === 'text' ? {$fieldText:r.value.trim()} : r.mode === 'fields' ? r.value.split(',').map(x=>field(x)) : field(r.value)]));
    const root = {projectId:{$projectId:true},batchId:field(this.batch),sourcePdfPath:field(this.source)};
    const division = {recordKey:field(this.record),pageStart:field(this.start),pageEnd:field(this.end),metadata:{...resolve(this.groups[0].rows),pdfMetadata:{native:resolve(this.groups[1].rows),additional:resolve(this.groups[2].rows)}}};
    // Escape all SQL values, including JSON, without dollar-quote delimiter collisions.
    const literal = (value: string) => "E'" + value.replaceAll('\\','\\\\').replaceAll("'","''") + "'";
    return `INSERT INTO export_project_config\n(project_id, project_name, source_schema, source_view, batch_filter_column, order_by_column, root_template, division_template)\nVALUES (\n${literal(this.projectId)}::uuid,\n${literal(project.name)},\n${literal(this.schema.trim())},\n${literal(this.view.trim())},\n${literal(this.batch.trim())},\n${literal(this.order.trim())},\n${literal(JSON.stringify(root,null,2))}::jsonb,\n${literal(JSON.stringify(division,null,2))}::jsonb\n);`;
  }
  validate(): boolean {
    this.error = ''; this.notice = '';
    if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(this.projectId)) this.error = 'Escribe un UUID válido para el proyecto.';
    else if (!this.projectName.trim()) this.error = 'Escribe el nombre del proyecto.';
    else if ([this.schema,this.view,this.batch,this.order,this.source,this.record,this.start,this.end].some(x=>!x.trim())) this.error = 'Completa todos los campos de origen y divisiones.';
    for (const g of this.groups) {
      if (g.rows.some(r=>!r.key.trim() || (r.mode !== 'constant' && r.value.split(',').some(x=>!x.trim())))) this.error = 'Completa los nombres y columnas de metadata.';
      if (new Set(g.rows.map(r=>r.key.trim())).size !== g.rows.length) this.error = 'Hay propiedades repetidas dentro de una sección de metadata.';
    }
    if (this.groups[0].rows.some(r=>r.key.trim()==='pdfMetadata')) this.error = 'pdfMetadata está reservado para las propiedades del PDF.';
    return !this.error;
  }
  async copy(): Promise<void> {
    if (!this.validate()) return;
    try { await navigator.clipboard.writeText(this.sql); this.notice='SQL copiado.'; }
    catch { this.error='No se pudo copiar. Selecciona el SQL o descárgalo.'; }
  }
  download(): void {
    if (!this.validate()) return;
    const url=URL.createObjectURL(new Blob([this.sql],{type:'text/plain;charset=utf-8'}));
    const a=document.createElement('a'); a.href=url; a.download=`export-project-${this.projectId}.sql`; a.click();
    setTimeout(()=>URL.revokeObjectURL(url),1000);
  }
}
