import { Injectable } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class ApiService {
  constructor(private readonly http: HttpClient) {}

  get baseUrl(): string { return localStorage.getItem('exporterApiUrl') || ''; }
  set baseUrl(v: string) { localStorage.setItem('exporterApiUrl', v.replace(/\/$/, '')); }
  get apiKey(): string { return sessionStorage.getItem('exporterApiKey') || ''; }
  set apiKey(v: string) { sessionStorage.setItem('exporterApiKey', v); }

  private get isLocalDevelopment(): boolean {
    const url = this.baseUrl || window.location.origin;
    return /(^|\/\/)(localhost|127\.0\.0\.1)(:\d+)?($|\/)/i.test(url);
  }
  private headers(): HttpHeaders {
    // Production authenticates through Windows/AD; never send a development
    // API key to a corporate endpoint, even if one remains in sessionStorage.
    return this.isLocalDevelopment && this.apiKey ? new HttpHeaders({ 'X-API-Key': this.apiKey }) : new HttpHeaders();
  }
  get<T>(path: string): Promise<T> { return firstValueFrom(this.http.get<T>(this.baseUrl + path, { headers: this.headers(), withCredentials: true })); }
  post<T>(path: string, body: unknown): Promise<T> { return firstValueFrom(this.http.post<T>(this.baseUrl + path, body, { headers: this.headers(), withCredentials: true })); }
  put<T>(path: string, body: unknown): Promise<T> { return firstValueFrom(this.http.put<T>(this.baseUrl + path, body, { headers: this.headers(), withCredentials: true })); }
}
