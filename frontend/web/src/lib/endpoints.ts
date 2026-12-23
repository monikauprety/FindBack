import type {
  AppNotification, AuthResult, Category, Claim, ClaimMessage, ContactExchange, ContactMethod, Dashboard, FlagReason, FoundReportInput, HandoverCode, ImageInfo, ItemType,
  LostReportInput, Match, MatchResponse, MyReport, PagedResult, Place, ReportDetail, ReportStatus, ReportSummary, SearchSort,
  StatusHistoryEntry, UserProfile,
} from '@shared/api-types';
import { api, qs, type Options } from './api';

const t = (type: ItemType) => type.toLowerCase();

export interface RegistrationDetails {
  fullName: string;
  phoneNumber: string;
  acceptPrivacyNotice: boolean;
  consentVersion: string;
}

export const authApi = {
  consent: () => api<{ version: string }>('/api/auth/consent', { auth: false }),
  /** Exchanges a Firebase ID token for a FindBack session; registration details only on an account's first sign-in. */
  firebase: (idToken: string, registration?: RegistrationDetails, onStage?: Options['onStage']) =>
    api<AuthResult>('/api/auth/firebase', { method: 'POST', json: { idToken, ...registration }, auth: false, botCheck: true, onStage }),
  logout: (allDevices = false) => api<void>('/api/auth/logout', { method: 'POST', json: { allDevices } }),
};

export const accountApi = {
  me: () => api<UserProfile>('/api/account'),
  update: (fullName: string, phoneNumber: string) => api<UserProfile>('/api/account', { method: 'PUT', json: { fullName, phoneNumber } }),
  /** Needs an ID token of the caller's own Firebase user after a phone number was linked to it. */
  verifyPhone: (idToken: string) => api<UserProfile>('/api/account/phone/verify', { method: 'POST', json: { idToken } }),
  /** Needs an ID token from a Firebase sign-in made in the last few minutes. */
  remove: (idToken: string) => api<void>('/api/account/delete', { method: 'POST', json: { idToken } }),
};

export const catalogApi = {
  categories: () => api<Category[]>('/api/categories'),
  places: (q?: string) => api<Place[]>(`/api/places${qs({ q })}`),
};

export interface SearchParams {
  q?: string;
  type?: ItemType;
  categoryId?: number;
  area?: string;
  from?: string;
  to?: string;
  status?: ReportStatus;
  sort?: SearchSort;
  page?: number;
  pageSize?: number;
}

export const reportsApi = {
  search: (p: SearchParams) => api<PagedResult<ReportSummary>>(`/api/search${qs({ ...p })}`),
  get: (type: ItemType, id: number) => api<ReportDetail>(`/api/reports/${t(type)}/${id}`),
  mine: () => api<MyReport[]>('/api/reports/mine'),
  dashboard: () => api<Dashboard>('/api/dashboard'),
  history: (type: ItemType, id: number) => api<StatusHistoryEntry[]>(`/api/reports/${t(type)}/${id}/history`),
  createLost: (body: LostReportInput) => api<ReportDetail>('/api/reports/lost', { method: 'POST', json: body }),
  updateLost: (id: number, body: LostReportInput) => api<ReportDetail>(`/api/reports/lost/${id}`, { method: 'PUT', json: body }),
  createFound: (body: FoundReportInput) => api<ReportDetail>('/api/reports/found', { method: 'POST', json: body }),
  updateFound: (id: number, body: FoundReportInput) => api<ReportDetail>(`/api/reports/found/${id}`, { method: 'PUT', json: body }),
  withdraw: (type: ItemType, id: number) => api<ReportDetail>(`/api/reports/${t(type)}/${id}/withdraw`, { method: 'POST', json: {} }),
  reactivate: (type: ItemType, id: number) => api<ReportDetail>(`/api/reports/${t(type)}/${id}/reactivate`, { method: 'POST', json: {} }),
  recovered: (type: ItemType, id: number) => api<ReportDetail>(`/api/reports/${t(type)}/${id}/recovered`, { method: 'POST', json: {} }),
  remove: (type: ItemType, id: number) => api<void>(`/api/reports/${t(type)}/${id}`, { method: 'DELETE' }),
  uploadImage: (type: ItemType, id: number, file: File) => {
    const form = new FormData();
    form.append('file', file);
    return api<ImageInfo>(`/api/reports/${t(type)}/${id}/images`, { method: 'POST', form });
  },
  deleteImage: (type: ItemType, id: number, imageId: string) => api<void>(`/api/reports/${t(type)}/${id}/images/${imageId}`, { method: 'DELETE' }),
  matches: (type: ItemType, id: number) => api<Match[]>(`/api/reports/${t(type)}/${id}/matches`),
  claims: (type: ItemType, id: number) => api<Claim[]>(`/api/reports/${t(type)}/${id}/claims`),
};

export const matchesApi = {
  respond: (id: number, response: MatchResponse) => api<Match>(`/api/matches/${id}/respond`, { method: 'POST', json: { response } }),
};

export const claimsApi = {
  create: (body: { itemType: ItemType; itemId: number; matchId?: number | null; message: string; answers: string[]; number?: string | null; contactMethod: ContactMethod }) =>
    api<Claim>('/api/claims', { method: 'POST', json: body }),
  get: (id: number) => api<Claim>(`/api/claims/${id}`),
  /** `answerMatches`: for each answer, whether it fits the item. Accepting needs a yes for every one. */
  accept: (id: number, answerMatches: (boolean | null)[], note?: string) => api<Claim>(`/api/claims/${id}/accept`, { method: 'POST', json: { answerMatches, note } }),
  reject: (id: number, answerMatches: (boolean | null)[], note?: string) => api<Claim>(`/api/claims/${id}/reject`, { method: 'POST', json: { answerMatches, note } }),
  withdraw: (id: number) => api<Claim>(`/api/claims/${id}/withdraw`, { method: 'POST', json: {} }),
  release: (id: number, note?: string) => api<Claim>(`/api/claims/${id}/release`, { method: 'POST', json: { note } }),
  contact: (id: number) => api<ContactExchange>(`/api/claims/${id}/contact`),
  messages: (id: number) => api<ClaimMessage[]>(`/api/claims/${id}/messages`),
  sendMessage: (id: number, body: string) => api<ClaimMessage>(`/api/claims/${id}/messages`, { method: 'POST', json: { body } }),
  handoverCode: (id: number) => api<HandoverCode>(`/api/claims/${id}/handover-code`, { method: 'POST', json: {} }),
  handover: (id: number, code: string) => api<Claim>(`/api/claims/${id}/handover`, { method: 'POST', json: { code } }),
  report: (id: number, reason: string) => api<Claim>(`/api/claims/${id}/report`, { method: 'POST', json: { reason } }),
};

export const notificationsApi = {
  list: (page = 1) => api<PagedResult<AppNotification>>(`/api/notifications${qs({ page, pageSize: 30 })}`),
  unreadCount: () => api<{ count: number }>('/api/notifications/unread-count'),
  markRead: (id: number) => api<void>(`/api/notifications/${id}/read`, { method: 'POST', json: {} }),
  markAllRead: () => api<{ updated: number }>('/api/notifications/read-all', { method: 'POST', json: {} }),
};

export const flagsApi = {
  create: (itemType: ItemType, itemId: number, reason: FlagReason, details: string) =>
    api<void>('/api/flags', { method: 'POST', json: { itemType, itemId, reason, details } }),
};
