import { CommonModule } from '@angular/common';
import { ChangeDetectorRef, Component, OnInit, OnDestroy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from './api.service';
import { MappingComponent } from './mapping.component';

type Tab = 'dashboard' | 'projects' | 'exports' | 'workers' | 'settings' | 'mapping' | 'ocr-direct';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, FormsModule, MappingComponent],
  templateUrl: './app.component.html',
  styleUrl: './app.component.css'
})
export class AppComponent implements OnInit, OnDestroy {
  tab: Tab = 'dashboard';
  jobs: any[] = [];
  selectedExport: any = null;
  private timer?: ReturnType<typeof setInterval>;
  ngOnDestroy(): void { if (this.timer) clearInterval(this.timer); }
  async viewJobs(e: any): Promise<void> {
    this.selectedExport = e;
    await this.run(async () => { this.jobs = await this.api.get<any[]>(`/api/v1/exports/${e.id}/jobs`); });
  }
  loading = false;
  error = '';
  message = '';
  dashboard: any = {};
  dashboardProject = '';
  readonly chartStates = [
    {key:'COMPLETED',label:'Completados',color:'#24844b'},
    {key:'COMPLETED_WITH_ERRORS',label:'Con errores',color:'#d58a16'},
    {key:'FAILED',label:'Fallidos',color:'#c74747'},
    {key:'PROCESSING',label:'Procesando',color:'#346bba'},
    {key:'QUEUED',label:'En cola',color:'#8393aa'},
    {key:'CANCELLED',label:'Cancelados',color:'#8a689f'}
  ];
  get dashboardStats(): any[] { return (this.dashboard.exportStats || []).filter((r:any) => !this.dashboardProject || r.projectId === this.dashboardProject); }
  stateCount(status: string, projectId?: string): number { return this.dashboardStats.filter(r=>r.status===status && (!projectId || r.projectId===projectId)).reduce((sum,r)=>sum+r.count,0); }
  get expeditionTotal(): number { return this.dashboardStats.reduce((sum,r)=>sum+r.count,0); }
  get processedTotal(): number { return ['COMPLETED','COMPLETED_WITH_ERRORS','FAILED'].reduce((sum,s)=>sum+this.stateCount(s),0); }
  get chartProjects(): any[] { return this.projects.filter(p=>!this.dashboardProject || p.id===this.dashboardProject); }
  projectTotal(id: string): number { return this.dashboardStats.filter(r=>r.projectId===id).reduce((sum,r)=>sum+r.count,0); }
  get maxProjectTotal(): number { return Math.max(1,...this.chartProjects.map(p=>this.projectTotal(p.id))); }
  projects: any[] = [];
  exports: any[] = [];
  exportStatusFilter = 'ALL';
  exportSearch = '';
  workers: any[] = [];
  apiUrl = '';
  apiKey = '';
  directOcrProjectId = '';
  directOcrOutputRoot = '';
  directOcrPaths: string[] = [];
  directOcrReplaceOriginal = false;

  project: any = this.emptyProject();
  exportForm: any = { projectId: '', batchId: '', sourcePdfPath: '', options: {} };

  constructor(public readonly api: ApiService, private readonly cdr: ChangeDetectorRef) {}

  async ngOnInit(): Promise<void> {
    this.apiUrl = this.api.baseUrl;
    this.apiKey = this.api.apiKey;
    await this.refreshAll();
    this.timer = setInterval(() => { if (!this.loading && !document.hidden) void this.refreshTab(); }, 10000);
  }

  emptyProject(): any {
    return {
      code: '', name: '', active: true,
      // Production containers run on Linux; the host SMB share is mounted at /data/output.
      outputRoot: '/data/output', folderTemplate: '{EXPEDIENTE}/{TIPO_DOCUMENTAL}', fileNameTemplate: '{RADICADO}_{TIPO_DOCUMENTAL}.pdf',
      indexSourceType: 'Internal', indexConnectionKey: '', indexQuery: '',
      ocrMode: 'AUTO', ocrLanguage: 'spa', autoRotate: true, deskew: true, clean: true,
      compressionEnabled: false, compressionProfile: 'ebook',
      pdfAProfile: 'NONE', requirePdfAValidation: false,
      embedMetadata: true, embedXmp: false,
      metadataMapJson: '{"RADICADO":"Title","TIPO_DOCUMENTAL":"Subject","EXPEDIENTE":"Expediente"}',
      deliveryProfileJson: '{"emitManifest":true,"emitMetadataJson":true,"emitMetadataXml":false,"emitTextArtifacts":true,"emitQualityReport":true,"emitExceptions":true,"requireCompleteExpedient":false,"requiredMetadata":[]}',
      indexProfileJson: '{"recordKey":"recordKey","pageStart":"pageStart","pageEnd":"pageEnd","metadataPath":"metadata"}',
      minCpuFreePercent: 50, minRamFreePercent: 50, maxWorkers: 40, maxConcurrentJobsPerWorker: 5,
      allowApiOverrides: true
    };
  }

  async selectTab(tab: Tab): Promise<void> { this.tab = tab; await this.refreshTab(); }

  async loadDirectOcrFile(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0]; if (!file) return;
    const text = await file.text();
    this.directOcrPaths = text.split(/\r?\n/).map(x => x.trim()).filter(x => x && !x.startsWith('#'));
    this.message = `${this.directOcrPaths.length} rutas cargadas.`;
  }

  async startDirectOcr(): Promise<void> {
    await this.run(async () => {
      if (!this.directOcrProjectId || (!this.directOcrReplaceOriginal && !this.directOcrOutputRoot) || !this.directOcrPaths.length) throw new Error('Selecciona proyecto, salida/TXT y TXT.');
      const result = await this.api.post<any>('/api/v1/ocr-direct', { projectId: this.directOcrProjectId, outputRoot: this.directOcrOutputRoot || '.', pdfPaths: this.directOcrPaths, ocrLanguage: 'spa', maxWorkers: 40, maxConcurrentJobsPerWorker: 5, replaceOriginal: this.directOcrReplaceOriginal });
      this.message = `OCR directo enviado: ${result.total} PDFs en el lote ${result.batchId}.`;
      await this.refreshAll();
    });
  }

  async refreshAll(): Promise<void> {
    await this.run(async () => {
      [this.dashboard, this.projects, this.exports, this.workers] = await Promise.all([
        this.api.get<any>('/api/v1/dashboard'), this.api.get<any[]>('/api/v1/projects'), this.api.get<any[]>('/api/v1/exports'), this.api.get<any[]>('/api/v1/workers')
      ]);
      if (!this.exportForm.projectId && this.projects.length) this.exportForm.projectId = this.projects[0].id;
    });
  }

  async refreshTab(): Promise<void> {
    await this.run(async () => {
      if (this.tab === 'dashboard') this.dashboard = await this.api.get<any>('/api/v1/dashboard');
      if (this.tab === 'projects' || this.tab === 'mapping') this.projects = await this.api.get<any[]>('/api/v1/projects');
      if (this.tab === 'exports') {
        this.exports = await this.api.get<any[]>('/api/v1/exports');
        // Keep the detail panel in sync with the refreshed export instead of
        // displaying the snapshot captured when the user opened it.
        if (this.selectedExport) {
          this.selectedExport = this.exports.find(e => e.id === this.selectedExport.id) ?? null;
          if (this.selectedExport) this.jobs = await this.api.get<any[]>(`/api/v1/exports/${this.selectedExport.id}/jobs`);
        }
      }
      if (this.tab === 'workers') this.workers = await this.api.get<any[]>('/api/v1/workers');
    });
  }

  editProject(p: any): void { this.project = structuredClone(p); window.scrollTo({ top: 0, behavior: 'smooth' }); }
  newProject(): void { this.project = this.emptyProject(); }
  changePdfType(): void { this.project.requirePdfAValidation = this.project.pdfAProfile !== 'NONE'; }
  pdfTypeLabel(value: string): string { return value === 'NONE' ? 'PDF estándar' : value.replace(/B$/, 'b'); }

  async saveProject(): Promise<void> {
    await this.run(async () => {
      const body = { ...this.project }; delete body.id; delete body.createdAtUtc; delete body.updatedAtUtc;
      body.requirePdfAValidation = body.pdfAProfile !== 'NONE';
      if (this.project.id) await this.api.put(`/api/v1/projects/${this.project.id}`, body);
      else await this.api.post('/api/v1/projects', body);
      this.message = 'Proyecto guardado.';
      this.project = this.emptyProject();
      this.projects = await this.api.get<any[]>('/api/v1/projects');
    });
  }

  async createExport(): Promise<void> {
    await this.run(async () => {
      await this.api.post('/api/v1/exports', { ...this.exportForm, options: null });
      this.message = 'Exportación creada y enviada a cola.';
      this.exports = await this.api.get<any[]>('/api/v1/exports');
      this.dashboard = await this.api.get<any>('/api/v1/dashboard');
    });
  }

  async retryJob(jobId: string): Promise<void> {
    await this.run(async () => {
      await this.api.post(`/api/v1/jobs/${jobId}/retry`, {});
      this.message = 'Job reencolado.';
      if (this.selectedExport) this.jobs = await this.api.get<any[]>(`/api/v1/exports/${this.selectedExport.id}/jobs`);
      this.exports = await this.api.get<any[]>('/api/v1/exports');
    });
  }

  async retryExport(e: any, mode: 'failed' | 'all'): Promise<void> {
    await this.run(async () => {
      await this.api.post(`/api/v1/exports/${e.id}/retry?mode=${mode}`, {});
      this.message = mode === 'all' ? 'Expediente reprocesado.' : 'Trabajos fallidos reencolados.';
      this.exports = await this.api.get<any[]>('/api/v1/exports');
      this.jobs = await this.api.get<any[]>(`/api/v1/exports/${e.id}/jobs`);
      this.selectedExport = { ...e, status: 'QUEUED' };
    });
  }

  async cancelExport(e: any): Promise<void> {
    await this.run(async () => {
      await this.api.post(`/api/v1/exports/${e.id}/cancel`, {});
      this.message = 'Exportación cancelada.';
      this.exports = await this.api.get<any[]>('/api/v1/exports');
      if (this.selectedExport?.id === e.id) {
        this.selectedExport = { ...this.selectedExport, status: 'CANCELLED' };
        this.jobs = await this.api.get<any[]>(`/api/v1/exports/${e.id}/jobs`);
      }
    });
  }

  async toggleWorker(worker: any): Promise<void> {
    await this.run(async () => {
      await this.api.put(`/api/v1/workers/${encodeURIComponent(worker.id)}/enabled/${!worker.enabled}`, {});
      this.message = worker.enabled ? 'Worker desactivado.' : 'Worker activado.';
      this.workers = await this.api.get<any[]>('/api/v1/workers');
    });
  }

  saveSettings(): void {
    this.api.baseUrl = this.apiUrl;
    this.api.apiKey = this.apiKey;
    this.message = 'Configuración local guardada.';
    void this.refreshAll();
  }

  statusClass(status: string): string { return 'status ' + (status || '').toLowerCase().replaceAll('_', '-'); }
  pct(e: any): number { return !e.totalJobs ? 0 : Math.round(((e.completedJobs || 0) + (e.failedJobs || 0)) * 100 / e.totalJobs); }
  get filteredExports(): any[] {
    const q = this.exportSearch.trim().toLowerCase();
    return this.exports.filter(e =>
      (this.exportStatusFilter === 'ALL' || e.status === this.exportStatusFilter) &&
      (!q || `${e.batchId} ${e.project?.code || ''} ${e.project?.name || ''}`.toLowerCase().includes(q)));
  }
  clearExportFilters(): void { this.exportStatusFilter = 'ALL'; this.exportSearch = ''; }

  private async run(fn: () => Promise<void>): Promise<void> {
    this.loading = true; this.error = ''; this.message = '';
    try { await fn(); }
    catch (e: any) { this.error = e?.error?.error || e?.message || 'Error inesperado'; }
    finally { this.loading = false; this.cdr.markForCheck(); }
  }
}
