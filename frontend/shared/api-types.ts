/**
 * FindBack API contract types shared by the web app (frontend/web/) and the admin console (frontend/admin/).
 * Mirrors the C# DTOs in backend/src/FindBack.Application. Enums are serialised as strings.
 * Import with `import type` only, so no runtime module resolution is needed by Metro or Vite.
 */

export type ItemType = 'Lost' | 'Found';
export type ReportStatus = 'Active' | 'Matched' | 'Claimed' | 'Recovered' | 'Withdrawn' | 'Removed';
/** InApp: share nothing, write to each other in FindBack. */
export type ContactMethod = 'Email' | 'Phone' | 'EmailOrPhone' | 'InApp';
export type HoldingArrangement = 'WithFinder' | 'HandedToOffice' | 'HandedToSecurity' | 'Other';
export type IdentifierType = 'SerialNumber' | 'Imei' | 'DocumentNumber' | 'Other';
export type AccountState = 'PendingVerification' | 'Active' | 'Deactivated' | 'Deleted';
export type MatchState = 'Suggested' | 'Confirmed' | 'Dismissed' | 'Invalidated';
export type MatchResponse = 'Pending' | 'Confirmed' | 'Dismissed';
export type ClaimStatus = 'Pending' | 'Accepted' | 'Rejected' | 'Withdrawn' | 'Cancelled';
export type NumberCheck = 'NotAsked' | 'NotGiven' | 'NothingToCompare' | 'Match' | 'NoMatch';
export type FlagReason = 'Inaccurate' | 'Offensive' | 'Fraudulent' | 'UnsafeImage' | 'Other';
export type FlagReviewStatus = 'Pending' | 'Upheld' | 'Dismissed';
export type JobStatus = 'Pending' | 'Running' | 'Succeeded' | 'Failed';
export type NotificationType =
  | 'CandidateMatch' | 'MatchResponse' | 'ClaimSubmitted' | 'ClaimAccepted' | 'ClaimRejected'
  | 'ReportStatusChanged' | 'ReportModerated' | 'AccountNotice' | 'ClaimMessage';
export type SearchSort = 'Relevance' | 'Newest' | 'Oldest' | 'EventDateDesc';

/** RFC 9457 problem details as returned by the API. */
export interface ProblemDetails {
  status?: number;
  title?: string;
  code?: string;
  errors?: Record<string, string[]>;
  traceId?: string;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasNextPage: boolean;
}

export interface UserProfile {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  /** Only a verified number is ever shared with another person. */
  phoneVerified: boolean;
  emailVerified: boolean;
  accountState: AccountState;
  roles: string[];
  createdAt: string;
}

export interface AuthResult {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  user: UserProfile;
}

export interface Category {
  id: number;
  name: string;
  description: string | null;
  parentId: number | null;
  parentName: string | null;
  isActive: boolean;
  sortOrder: number;
}

export interface Place {
  id: number;
  name: string;
  areaOrCity: string | null;
  latitude: number | null;
  longitude: number | null;
  isCurated: boolean;
}

export interface ImageInfo {
  id: string;
  url: string;
  contentType: string;
  sizeBytes: number;
  uploadedAt: string;
}

export interface ReportSummary {
  type: ItemType;
  id: number;
  title: string;
  categoryName: string;
  categoryId: number;
  placeName: string | null;
  areaOrCity: string | null;
  eventDate: string;
  status: ReportStatus;
  thumbnailUrl: string | null;
  createdAt: string;
  relevance: number | null;
}

export interface ReportDetail {
  type: ItemType;
  id: number;
  title: string;
  description: string;
  category: Category;
  location: Place | null;
  placeDetail: string | null;
  eventDate: string;
  color: string | null;
  brand: string | null;
  model: string | null;
  material: string | null;
  size: string | null;
  identifyingMarks: string | null;
  hasUniqueIdentifier: boolean;
  uniqueIdentifierType: IdentifierType | null;
  uniqueIdentifierHint: string | null;
  preferredContactMethod: ContactMethod | null;
  holdingArrangement: HoldingArrangement | null;
  holdingLocation: string | null;
  questions: string[];
  /** Found reports: claimants are asked for the serial, IMEI or document number. */
  asksForNumber: boolean;
  withheldDetails: string | null;
  status: ReportStatus;
  images: ImageInfo[];
  /** Photos of documents are shown only to an accepted claimant. */
  photosHidden: boolean;
  isOwner: boolean;
  createdAt: string;
  updatedAt: string;
  closedAt: string | null;
  moderationNote: string | null;
  myClaimId: number | null;
  myClaimStatus: ClaimStatus | null;
  /** For a non-owner: whether a (new) claim is allowed now, and if not yet, from when. */
  canClaim: boolean;
  claimRetryAt: string | null;
  /** Owner and moderators only: hidden from everyone else until its flags are reviewed. */
  hiddenPendingReview: boolean;
}

export interface PlaceInput {
  locationId?: number | null;
  name?: string | null;
  areaOrCity?: string | null;
  latitude?: number | null;
  longitude?: number | null;
}

export interface ReportInputBase {
  title: string;
  categoryId: number;
  description: string;
  color?: string | null;
  brand?: string | null;
  model?: string | null;
  material?: string | null;
  size?: string | null;
  identifyingMarks?: string | null;
  uniqueIdentifier?: { type: IdentifierType; value: string } | null;
  clearUniqueIdentifier?: boolean;
  place?: PlaceInput | null;
  placeDetail?: string | null;
  preferredContactMethod: ContactMethod;
}

export interface LostReportInput extends ReportInputBase {
  lostDate: string;
}

export interface FoundReportInput extends ReportInputBase {
  foundDate: string;
  holdingArrangement: HoldingArrangement;
  holdingLocation?: string | null;
  withheldDetails?: string | null;
  questions: string[];
}

export interface StatusHistoryEntry {
  fromStatus: ReportStatus | null;
  toStatus: ReportStatus;
  note: string | null;
  changedAt: string;
  changedByOwner: boolean;
}

export interface MyReport {
  type: ItemType;
  id: number;
  title: string;
  categoryName: string;
  eventDate: string;
  status: ReportStatus;
  thumbnailUrl: string | null;
  activeMatchCount: number;
  pendingClaimCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface Evidence {
  code: 'identifier' | 'category' | 'date' | 'location' | 'text' | 'attributes';
  text: string;
  contribution: number;
}

export interface Match {
  id: number;
  myReportType: ItemType;
  myReportId: number;
  myReportTitle: string;
  counterpart: ReportSummary;
  score: number;
  strengthLabel: string;
  identifierMatch: boolean;
  evidence: Evidence[];
  status: MatchState;
  myResponse: MatchResponse;
  otherPartyResponse: MatchResponse;
  generatedAt: string;
  myClaimId: number | null;
}

export interface Claim {
  id: number;
  itemType: ItemType;
  itemId: number;
  itemTitle: string;
  status: ClaimStatus;
  message: string;
  answers: ClaimAnswer[];
  /** Only for the reporter. */
  numberCheck: NumberCheck | null;
  responseNote: string | null;
  createdAt: string;
  respondedAt: string | null;
  iAmClaimant: boolean;
  claimantFirstName: string | null;
  matchId: number | null;
  handedOverAt: string | null;
  /** The rest is filled only when a single claim is loaded; the history only for the reporter. */
  claimantHistory: ClaimantHistory | null;
  showsHandoverCode: boolean;
  entersHandoverCode: boolean;
  reportedByMe: boolean;
}

export interface ClaimAnswer {
  question: string;
  answer: string;
  /** The reporter's judgement; always null for the claimant. */
  matches: boolean | null;
}

export interface ClaimMessage {
  id: number;
  mine: boolean;
  body: string;
  createdAt: string;
}

export interface HandoverCode {
  code: string;
  expiresAt: string;
}

export interface ClaimantHistory {
  memberSince: string;
  phoneVerified: boolean;
  claimsMade: number;
  claimsAccepted: number;
  claimsRejected: number;
  claimsFraudulent: number;
  handoversConfirmed: number;
  otherOpenClaims: number;
  earlierOnThisReport: { id: number; status: ClaimStatus; answers: ClaimAnswer[]; createdAt: string }[];
}

export interface ContactParty {
  name: string;
  email: string | null;
  phone: string | null;
  preferredContactMethod: ContactMethod;
}

export interface ContactExchange {
  claimId: number;
  reportOwner: ContactParty;
  claimant: ContactParty;
  reminder: string;
}

export interface AppNotification {
  id: number;
  type: NotificationType;
  title: string;
  message: string;
  relatedEntityType: string | null;
  relatedEntityId: string | null;
  isRead: boolean;
  createdAt: string;
}

export interface Dashboard {
  reports: MyReport[];
  matches: Match[];
  claims: Claim[];
  unreadNotifications: number;
}

// ---------- Admin ----------

export interface AdminUser {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  accountState: AccountState;
  emailVerified: boolean;
  roles: string[];
  createdAt: string;
  deactivationReason: string | null;
  lostReports: number;
  foundReports: number;
}

export interface AdminReport {
  type: ItemType;
  id: number;
  title: string;
  categoryName: string;
  status: ReportStatus;
  eventDate: string;
  ownerId: string;
  ownerName: string;
  pendingFlags: number;
  imageCount: number;
  createdAt: string;
  isDeleted: boolean;
}

export interface AdminClaim {
  id: number;
  itemType: ItemType;
  itemId: number;
  itemTitle: string;
  status: ClaimStatus;
  createdAt: string;
  claimantId: string;
  claimantName: string;
  claimantEmail: string;
  claimantState: AccountState;
  claimantPhoneVerified: boolean;
  claimantSince: string;
  claimantClaims: number;
  claimantRejected: number;
  claimantFraudulent: number;
  reporterId: string;
  reporterName: string;
  message: string;
  answers: ClaimAnswer[];
  numberCheck: NumberCheck;
  handedOverAt: string | null;
  reportedAt: string | null;
  reportedByClaimant: boolean;
  reportReason: string | null;
  moderatedAt: string | null;
  moderationNote: string | null;
  isFraudulent: boolean;
}

export interface AdminClaimMessage {
  fromClaimant: boolean;
  body: string;
  createdAt: string;
}

export interface AdminFlag {
  id: number;
  itemType: ItemType;
  itemId: number;
  itemTitle: string;
  reason: FlagReason;
  details: string;
  reviewStatus: FlagReviewStatus;
  reviewOutcome: string | null;
  createdAt: string;
  reviewedAt: string | null;
  itemStatus: ReportStatus;
}

export interface DailyCount {
  date: string;
  lost: number;
  found: number;
}

export interface Stats {
  totalUsers: number;
  activeUsers: number;
  pendingVerificationUsers: number;
  deactivatedUsers: number;
  openLostReports: number;
  openFoundReports: number;
  recoveredReports: number;
  removedReports: number;
  activeMatches: number;
  confirmedMatches: number;
  pendingClaims: number;
  acceptedClaims: number;
  reportedClaims: number;
  pendingFlags: number;
  failedJobs: number;
  pendingJobs: number;
  reportsLast30Days: DailyCount[];
}

export interface AuditEntry {
  id: number;
  actorUserId: string | null;
  actorName: string | null;
  action: string;
  entityType: string;
  entityId: string;
  details: string | null;
  timestamp: string;
}

export interface Job {
  id: number;
  jobType: string;
  payload: string;
  status: JobStatus;
  attempts: number;
  createdAt: string;
  nextAttemptAt: string;
  completedAt: string | null;
  lastError: string | null;
}

export interface MatchingSettings {
  textWeight: number;
  categoryWeight: number;
  locationWeight: number;
  attributeWeight: number;
  dateWeight: number;
  threshold: number;
  dateWindowDays: number;
  dateToleranceDays: number;
  locationRadiusKm: number;
  relatedCategoryScore: number;
  maxCandidatesPerReport: number;
  updatedAt?: string | null;
  version?: string | null;
}
