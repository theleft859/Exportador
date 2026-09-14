import { Injectable } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class ApiService {
  constructor(private readonly http: HttpClient) {}

  get baseUrl(): string { return localStorage.getItem('exporterApiUrl') || 'http://localhost:5080'; }
  set baseUrl(v: string) { localStorage.setItem('exporterApiUrl', v.replace(/\/$/, '')); }
  get apiKey(): string { return localStorage.getItem('exporterApiKey') || 'change-me-api-key'; }
  set apiKey(v: string) { localStorage.setItem('exporterApiKey', v); }

  private headers(): HttpHeaders { return new HttpHeaders({ 'X-API-Key': this.apiKey }); }
  get<T>(path: string): Promise<T> { return firstValueFrom(this.http.get<T>(this.baseUrl + path, { headers: this.headers() })); }
  post<T>(path: string, body: unknown): Promise<T> { return firstValueFrom(this.http.post<T>(this.baseUrl + path, body, { headers: this.headers() })); }
  put<T>(path: string, body: unknown): Promise<T> { return firstValueFrom(this.http.put<T>(this.baseUrl + path, body, { headers: this.headers() })); }
}
