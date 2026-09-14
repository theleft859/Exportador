import { CommonModule } from '@angular/common';
import { ChangeDetectorRef, Component, OnInit, OnDestroy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from './api.service';

type Tab = 'dashboard' | 'projects' | 'exports' | 'workers' | 'settings';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, FormsModule],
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
  projects: any[] = [];
  exports: any[] = [];
  workers: any[] = [];
  apiUrl = '';
  apiKey = '';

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
      outputRoot: 'D:\\Exportaciones', folderTemplate: '{EXPEDIENTE}\\{TIPO_DOCUMENTAL}', fileNameTemplate: '{RADICADO}_{TIPO_DOCUMENTAL}.pdf',
      indexSourceType: 'Internal', indexConnectionKey: '', indexQuery: '',
      ocrMode: 'AUTO', ocrLanguage: 'spa', autoRotate: true, deskew: true, clean: true,
      compressionEnabled: false, compressionProfile: 'ebook',
      pdfAProfile: 'NONE', requirePdfAValidation: false,
      embedMetadata: true, embedXmp: false,
      metadataMapJson: '{"RADICADO":"Title","TIPO_DOCUMENTAL":"Subject","EXPEDIENTE":"Expediente"}',
      minCpuFreePercent: 50, minRamFreePercent: 50, maxWorkers: 30, maxConcurrentJobsPerWorker: 1,
      allowApiOverrides: true
    };
  }

  async selectTab(tab: Tab): Promise<void> { this.tab = tab; await this.refreshTab(); }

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
      if (this.tab === 'projects') this.projects = await this.api.get<any[]>('/api/v1/projects');
      if (this.tab === 'exports') this.exports = await this.api.get<any[]>('/api/v1/exports');
      if (this.tab === 'exports' && this.selectedExport) this.jobs = await this.api.get<any[]>(`/api/v1/exports/${this.selectedExport.id}/jobs`);
      if (this.tab === 'workers') this.workers = await this.api.get<any[]>('/api/v1/workers');
    });
  }

  editProject(p: any): void { this.project = structuredClone(p); window.scrollTo({ top: 0, behavior: 'smooth' }); }
  newProject(): void { this.project = this.emptyProject(); }

  async saveProject(): Promise<void> {
    await this.run(async () => {
      const body = { ...this.project }; delete body.id; delete body.createdAtUtc; delete body.updatedAtUtc;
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

  saveSettings(): void {
    this.api.baseUrl = this.apiUrl;
    this.api.apiKey = this.apiKey;
    this.message = 'Configuración local guardada.';
    void this.refreshAll();
  }

  statusClass(status: string): string { return 'status ' + (status || '').toLowerCase().replaceAll('_', '-'); }
  pct(e: any): number { return !e.totalJobs ? 0 : Math.round(((e.completedJobs || 0) + (e.failedJobs || 0)) * 100 / e.totalJobs); }

  private async run(fn: () => Promise<void>): Promise<void> {
    this.loading = true; this.error = ''; this.message = '';
    try { await fn(); }
    catch (e: any) { this.error = e?.error?.error || e?.message || 'Error inesperado'; }
    finally { this.loading = false; this.cdr.markForCheck(); }
  }
}
