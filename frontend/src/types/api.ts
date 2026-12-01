export type FiscalStatus = 'NotConsulted' | 'Processing' | 'Regular' | 'Attention' | 'Irregular' | 'QueryError' | 'DataUnavailable';
export type FiscalStatusValue = FiscalStatus | number | string | null | undefined;
export type IssueSeverity = 'Informational' | 'Low' | 'Medium' | 'High' | 'Critical';
export type IssueSeverityValue = IssueSeverity | number | string | null | undefined;
export type IssueStatus = 'Open' | 'InReview' | 'Resolved' | 'Ignored' | 'Reopened';
export type UserRole = 'Owner' | 'Administrator' | 'Accountant' | 'Assistant' | 'ReadOnly';
export type SubscriptionStatus = 'Trial' | 'Free' | 'Active' | 'PastDue' | 'Blocked' | 'Canceled';

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  expiresAt: string;
  organizationId: string;
  name: string;
  role: string;
}

export interface DashboardSummary {
  totalCompanies: number;
  regularCompanies: number;
  attentionCompanies: number;
  irregularCompanies: number;
  openIssues: number;
  recentAlerts: number;
  consultations: number;
  highRiskCompanies: number;
  criticalRiskCompanies: number;
  notConsultedCompanies: number;
  queryErrorCompanies: number;
  companiesWithPublicData: number;
  simplesOptInCompanies: number;
  simplesNotOptInCompanies: number;
  recommendationsGenerated: number;
  topRiskCompanies: DashboardRiskCompany[];
  valueIndicators: DashboardValueIndicator[];
  planName: string;
  cnpjLimit: number;
  daysRemaining: number;
  analytics: DashboardPortfolioAnalytics;
  pastDueSince?: string;
  pastDueGraceEndsAt?: string;
  cancellationRequestedAt?: string;
  canCancel: boolean;
}

export interface DashboardPortfolioAnalytics {
  openIssues: number;
  inReviewIssues: number;
  reopenedIssues: number;
  resolvedIssues: number;
  ignoredIssues: number;
  criticalOpenIssues: number;
  uniqueRegulatoryMatters: number;
  uniqueCompanyMatterAssociations: number;
  regulatoryExecutions: number;
  successfulConsultations: number;
  failedConsultations: number;
  monthlyActivity: DashboardMonthActivity[];
}

export interface DashboardMonthActivity {
  year: number;
  month: number;
  consultations: number;
  newIssues: number;
  resolvedIssues: number;
  regulatoryAssociations: number;
  regulatoryExecutions: number;
}

export interface BillingPayment {
  providerPaymentId: string;
  amount: number;
  dueDate?: string;
  createdAt?: string;
  status: string;
  billingType?: string;
  invoiceUrl?: string;
  bankSlipUrl?: string;
}

export interface DashboardRiskCompany {
  id: string;
  legalName: string;
  cnpj: string;
  fiscalStatus: FiscalStatusValue;
  riskScore: number;
  riskLevel: string;
  openIssues: number;
}

export interface DashboardValueIndicator {
  title: string;
  value: string;
  description: string;
}

export interface CompanySummary {
  id: string;
  legalName: string;
  tradeName?: string;
  cnpj: string;
  fiscalStatus: FiscalStatusValue;
  status: string;
  lastConsultedAt?: string;
  nextConsultationAt?: string;
  openIssues: number;
  riskScore: number;
  riskLevel: string;
}

export interface CompanyDetails extends CompanySummary {
  customerId: string;
  stateRegistration?: string;
  taxRegime: number | string;
  email?: string;
  phone?: string;
  responsibleName?: string;
  notes?: string;
  tags?: string;
  operationalSegment?: string;
  fiscalProfile?: string;
  registrationStatus?: string;
  registrationStatusDate?: string;
  mainCnaeCode?: string;
  mainCnaeDescription?: string;
  publicAddress?: string;
  publicDataSource?: string;
  publicDataUpdatedAt?: string;
  isSimplesOption?: boolean;
  isMeiOption?: boolean;
  riskSummary?: string;
}

export interface CompanyImportResult {
  totalRows: number;
  imported: number;
  duplicated: number;
  invalid: number;
  rows: CompanyImportRowResult[];
}

export interface CompanyImportRowResult {
  rowNumber: number;
  cnpj?: string;
  status: string;
  message: string;
  companyId?: string;
}

export interface FiscalConsultation {
  id: string;
  companyId: string;
  provider: string;
  success: boolean;
  normalizedStatus: FiscalStatusValue;
  error?: string;
  durationMs: number;
  createdAt: string;
  findings: FiscalConsultationFinding[];
}

export interface FiscalConsultationFinding {
  title: string;
  description?: string;
  severity: IssueSeverityValue;
  recommendation?: string;
  evidenceType?: string;
}

export interface FiscalIssue {
  id: string;
  companyId: string;
  companyName: string;
  type: string;
  title: string;
  description: string;
  severity: IssueSeverityValue;
  status: IssueStatus;
  detectedAt: string;
  recommendation?: string;
  evidenceType: string;
  assignedToUserId?: string;
  assignedToName?: string;
  dueAt?: string;
  decision?: string;
  notes?: string;
}

export interface FiscalIssueDetails extends FiscalIssue {
  type: string;
  description: string;
  origin: string;
  externalIdentifier?: string;
  updatedAt: string;
  resolvedAt?: string;
  notes?: string;
  recommendation?: string;
  evidenceType: string;
  deduplicationKey: string;
  assignedToUserId?: string;
  assignedToName?: string;
  dueAt?: string;
  decision?: string;
  history: FiscalIssueHistory[];
}

export interface FiscalIssueHistory {
  id: string;
  action: string;
  previousStatus: IssueStatus;
  newStatus: IssueStatus;
  previousAssigneeUserId?: string;
  newAssigneeUserId?: string;
  previousAssigneeName?: string;
  newAssigneeName?: string;
  previousDueAt?: string;
  newDueAt?: string;
  previousDecision?: string;
  newDecision?: string;
  notes?: string;
  actorName?: string;
  createdAt: string;
}

export interface AlertItem {
  id: string;
  title: string;
  message: string;
  type: string;
  severity: IssueSeverityValue;
  isRead: boolean;
  createdAt: string;
  companyId?: string;
  fiscalIssueId?: string;
  issueType?: string | number;
}

export interface RegulatoryRadarSummary {
  generatedAt: string;
  hasSnapshot?: boolean;
  source: string;
  fromCache: boolean;
  cachedUntil?: string;
  monitoredThemes: string[];
  diagnostics: RegulatorySourceDiagnostic[];
  documentsStored: number;
  matchesStored: number;
  matchingModel: string;
  alerts: RegulatoryAlert[];
}

export interface RegulatoryTaxonomySummary {
  generatedAt: string;
  version: string;
  segments: RegulatoryTaxonomySegment[];
  profileHints: string[];
}

export interface RegulatoryTaxonomySegment {
  key: string;
  name: string;
  description: string;
  profileTerms: string[];
  regulatoryTerms: string[];
  businessValue: string;
  suggestedUse: string;
}

export interface RegulatorySourceHealthSummary {
  generatedAt: string;
  totalSources: number;
  onlineSources: number;
  attentionSources: number;
  offlineSources: number;
  lastSuccessfulRunAt?: string;
  sources: RegulatorySourceHealth[];
}

export interface RegulatorySourceHealth {
  sourceKey: string;
  sourceName: string;
  status: string;
  statusLabel: string;
  lastRunAt?: string;
  lastSuccessAt?: string;
  documentsFoundLastRun: number;
  documentsAcceptedLastRun: number;
  totalRuns: number;
  totalDocumentsAccepted: number;
  successRatePercent: number;
  averageDurationMs: number;
  lastError?: string;
  statusMessage?: string;
}

export interface CompanyAudit {
  companyId: string;
  legalName: string;
  tradeName?: string;
  cnpj: string;
  fiscalStatus: FiscalStatusValue;
  complianceStatus: string;
  riskScore: number;
  riskLevel: string;
  registrationStatus?: string;
  isSimplesOption?: boolean;
  isMeiOption?: boolean;
  mainCnaeCode?: string;
  mainCnaeDescription?: string;
  operationalSegment?: string;
  fiscalProfile?: string;
  lastConsultedAt?: string;
  openIssues: number;
  criticalIssues: number;
  regulatorySignals: number;
  minimumRegulatoryMatchScore: number;
  monitoring: CompanyMonitoringAnalytics;
  complianceSummary: string;
  nextAction: string;
  recommendations: AuditRecommendation[];
  cases: AuditCase[];
}

export interface CompanyMonitoringAnalytics {
  totalConsultations: number;
  successfulConsultations: number;
  failedConsultations: number;
  openIssues: number;
  inReviewIssues: number;
  reopenedIssues: number;
  resolvedIssues: number;
  ignoredIssues: number;
  criticalOpenIssues: number;
  uniqueRegulatoryMatters: number;
  lastRadarRunAt?: string;
  monthlyActivity: DashboardMonthActivity[];
}

export interface CompanyRegulatoryRun {
  runId: string;
  executedAt: string;
  sourceDataGeneratedAt: string;
  fromCache: boolean;
  success: boolean;
  documentsEvaluated: number;
  error?: string;
  matters: CompanyRegulatoryMatter[];
}

export interface CompanyRegulatoryMatter {
  title: string;
  summary: string;
  sourceName: string;
  sourceType: string;
  sourceUrl: string;
  theme: string;
  impactLevel: string;
  score: number;
  reason: string;
  matchedTerms: string;
  suggestedAction: string;
}

export interface AuditCase {
  id: string;
  title: string;
  severity: string;
  status: IssueStatus;
  detectedAt: string;
  assignedToUserId?: string;
  assignedToName?: string;
  dueAt?: string;
  decision?: string;
  notes?: string;
  recommendation?: string;
}

export interface AuditRecommendation {
  priority: string;
  title: string;
  description: string;
  evidence: string;
  suggestedAction: string;
  source: string;
  sourceUrl?: string;
}

export interface RegulatorySourceDiagnostic {
  sourceKey: string;
  sourceName: string;
  success: boolean;
  documentsFound: number;
  documentsAccepted: number;
  durationMs: number;
  error?: string;
  statusMessage?: string;
  startedAt: string;
  finishedAt?: string;
}

export interface RegulatoryAlert {
  id: string;
  title: string;
  summary: string;
  source: string;
  sourceUrl: string;
  sourceType: string;
  theme: string;
  impactLevel: string;
  impactReason: string;
  businessImpact: string;
  suggestedAction: string;
  presentedAt?: string;
  affectedCompaniesCount: number;
  affectedCompanies: RegulatoryAffectedCompany[];
}

export interface RegulatoryAffectedCompany {
  id: string;
  legalName: string;
  cnpj: string;
  reason: string;
  score: number;
  matchedTerms: string;
}

export interface Organization {
  id: string;
  name: string;
  document?: string;
  phone?: string;
  isActive: boolean;
}

export interface OrganizationUser {
  id: string;
  userId: string;
  name: string;
  email: string;
  phone?: string;
  role: UserRole;
  isActive: boolean;
  createdAt: string;
}

export interface UserInvitation {
  id: string;
  email: string;
  role: UserRole;
  expiresAt: string;
  acceptedAt?: string;
}

export interface Plan {
  code: string;
  name: string;
  cnpjLimit: number;
  userLimit: number;
  automatedMonitoring: boolean;
  monitoringIntervalMinutes: number;
  emailAlerts: boolean;
  fullHistory: boolean;
  monthlyPrice?: number | null;
  checkoutConfigured: boolean;
}

export interface Subscription {
  id: string;
  planCode: string;
  planName: string;
  status: SubscriptionStatus;
  startedAt: string;
  trialEndsAt?: string;
  endsAt?: string;
  cnpjLimit: number;
  userLimit: number;
  monitoringIntervalMinutes: number;
  activeCompanies: number;
  activeUsers: number;
  daysRemaining: number;
  pastDueSince?: string;
  pastDueGraceEndsAt?: string;
  cancellationRequestedAt?: string;
  canCancel: boolean;
}

export interface BillingCheckout {
  id: string;
  planCode: string;
  planName: string;
  monthlyPrice: number;
  status: string;
  checkoutUrl: string;
}

export interface BillingCheckoutStatus {
  id: string;
  planCode: string;
  planName: string;
  status: string;
  createdAt: string;
  paidAt?: string;
}

export interface FeatureFlags {
  allowManualConsultations: boolean;
}
