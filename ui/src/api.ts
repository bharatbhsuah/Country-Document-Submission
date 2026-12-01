export type Role = "Editor" | "Reviewer";
export type Status = "Draft" | "PendingReview" | "Returned" | "Approved" | "Distributed";

export interface User {
  id: string;
  name: string;
  email: string;
  role: Role;
  countries: string[];
}

export interface LoginResponse { token: string; expiresAt: string; user: User }
export interface Submission {
  id: string; countryCode: string; title: string; status: Status; createdAt: string; updatedAt: string;
  approvedAttemptId?: string; distributionRecipientId?: string; distributedAt?: string;
  currentAttempt?: { id: string; attemptNo: number; reviewerId: string; outcome: string; submittedAt: string; decidedAt?: string; comment?: string };
  approvedSnapshotId?: string;
}
export interface PagedResponse<T> { items: T[]; page: number; pageSize: number; totalCount: number }
export interface SubmissionListQuery { status?: string; countryCode?: string; page?: number; pageSize?: number }
export interface UserSummary { id: string; name: string; email: string }
export interface Recipient { id: string; name: string; countryCode: string }
export interface Attempt {
  id: string; attemptNo: number; reviewerId: string; submittedById: string; submittedAt: string; outcome: string; decidedAt?: string; comment?: string;
  snapshot: { id: string; fileName: string; contentType: string; size: number; sha256: string; createdAt: string };
}
export interface AuditEvent { id: string; action: string; actorId: string; actorRole: string; countryCode: string; fromStatus?: string; toStatus?: string; timestamp: string }

const baseUrl = import.meta.env.VITE_API_BASE_URL ?? "http://localhost:5140/api/v1";

async function request<T>(path: string, token?: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);
  if (token) headers.set("Authorization", `Bearer ${token}`);
  if (init.body && !(init.body instanceof FormData)) headers.set("Content-Type", "application/json");
  const response = await fetch(`${baseUrl}${path}`, { ...init, headers });
  if (!response.ok) {
    const problem = await response.json().catch(() => ({}));
    const details = problem.errors ? Object.values(problem.errors).flat().join(" ") : undefined;
    throw new Error(details || problem.detail || problem.title || `Request failed (${response.status})`);
  }
  return response.status === 204 ? undefined as T : response.json() as Promise<T>;
}

export const api = {
  login: (email: string, password: string) => request<LoginResponse>("/auth/login", undefined, { method: "POST", body: JSON.stringify({ email, password }) }),
  create: (token: string, countryCode: string, title: string) => request<Submission>("/submissions", token, { method: "POST", body: JSON.stringify({ countryCode, title }) }),
  list: (token: string, query: SubmissionListQuery) => {
    const parameters = new URLSearchParams();
    if (query.status) parameters.set("status", query.status);
    if (query.countryCode) parameters.set("countryCode", query.countryCode);
    parameters.set("page", String(query.page ?? 1));
    parameters.set("pageSize", String(query.pageSize ?? 20));
    return request<PagedResponse<Submission>>(`/submissions?${parameters}`, token);
  },
  submission: (token: string, id: string) => request<Submission>(`/submissions/${id}`, token),
  attempts: (token: string, id: string) => request<Attempt[]>(`/submissions/${id}/attempts`, token),
  audit: (token: string, id: string) => request<AuditEvent[]>(`/submissions/${id}/audit`, token),
  reviewers: (token: string, country: string) => request<UserSummary[]>(`/countries/${country}/reviewers`, token),
  recipients: (token: string, country: string) => request<Recipient[]>(`/countries/${country}/recipients`, token),
  upload: (token: string, id: string, file: File) => { const data = new FormData(); data.append("file", file); return request<Submission>(`/submissions/${id}/draft-document`, token, { method: "PUT", body: data }); },
  submit: (token: string, id: string, reviewerId: string) => request<Submission>(`/submissions/${id}/submit`, token, { method: "POST", body: JSON.stringify({ reviewerId }) }),
  approve: (token: string, id: string, comment: string) => request<Submission>(`/submissions/${id}/approve`, token, { method: "POST", body: JSON.stringify({ comment: comment || null }) }),
  return: (token: string, id: string, comment: string) => request<Submission>(`/submissions/${id}/return`, token, { method: "POST", body: JSON.stringify({ comment }) }),
  distribute: (token: string, id: string, recipientId: string) => request<Submission>(`/submissions/${id}/distribute`, token, { method: "POST", body: JSON.stringify({ recipientId }) }),
  download: async (token: string, submissionId: string, snapshotId: string) => {
    const response = await fetch(`${baseUrl}/submissions/${submissionId}/snapshots/${snapshotId}/download`, { headers: { Authorization: `Bearer ${token}` } });
    if (!response.ok) throw new Error(`Download failed (${response.status})`);
    const name = response.headers.get("content-disposition")?.match(/filename=\"?([^\";]+)\"?/)?.[1] ?? "document";
    const url = URL.createObjectURL(await response.blob());
    const link = Object.assign(document.createElement("a"), { href: url, download: name });
    link.click(); URL.revokeObjectURL(url);
  },
};
