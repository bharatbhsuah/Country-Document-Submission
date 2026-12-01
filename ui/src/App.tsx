import { useEffect, useState, type FormEvent } from "react";
import { api, type Attempt, type AuditEvent, type LoginResponse, type PagedResponse, type Recipient, type Status, type Submission, type UserSummary } from "./api";

type Session = Pick<LoginResponse, "token" | "user">;
type View = { kind: "list" } | { kind: "create" } | { kind: "detail"; id: string };
const sessionKey = "country-docs-session";
const statuses: Status[] = ["Draft", "PendingReview", "Returned", "Approved", "Distributed"];
const emptyList: PagedResponse<Submission> = { items: [], page: 1, pageSize: 20, totalCount: 0 };

const savedSession = (): Session | null => {
  try { return JSON.parse(localStorage.getItem(sessionKey) ?? "null") as Session | null; } catch { return null; }
};

export default function App() {
  const [session, setSession] = useState<Session | null>(savedSession);
  const [view, setView] = useState<View>({ kind: "list" });
  const [list, setList] = useState(emptyList);
  const [status, setStatus] = useState("");
  const [countryCode, setCountryCode] = useState("");
  const [page, setPage] = useState(1);
  const [refresh, setRefresh] = useState(0);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!session || view.kind !== "list") return;
    void api.list(session.token, { status, countryCode, page, pageSize: 20 })
      .then(response => { setList(response); setError(""); })
      .catch(reason => setError(message(reason)));
  }, [session, view.kind, status, countryCode, page, refresh]);

  const login = async (email: string, password: string) => {
    setBusy(true);
    try {
      const response = await api.login(email, password);
      const next = { token: response.token, user: response.user };
      localStorage.setItem(sessionKey, JSON.stringify(next));
      setSession(next); setError("");
    } catch (reason) { setError(message(reason)); }
    finally { setBusy(false); }
  };
  const logout = () => { localStorage.removeItem(sessionKey); setSession(null); setView({ kind: "list" }); setList(emptyList); };
  const showList = () => { setView({ kind: "list" }); setRefresh(value => value + 1); };

  if (!session) return <Login busy={busy} error={error} onLogin={login} />;
  if (view.kind === "detail") return <Detail token={session.token} user={session.user} id={view.id} onBack={showList} />;
  if (view.kind === "create") return <CreateSubmission token={session.token} countries={session.user.countries} onCreated={item => setView({ kind: "detail", id: item.id })} onCancel={showList} />;
  const lastPage = Math.max(1, Math.ceil(list.totalCount / list.pageSize));
  return <main>
    <header><h1>Country Documents</h1><span>{session.user.name} · {session.user.role}</span>{session.user.role === "Editor" && <button onClick={() => setView({ kind: "create" })}>New submission</button>}<button onClick={logout}>Log out</button></header>
    <div className="filters"><label>Status<select value={status} onChange={event => { setStatus(event.target.value); setPage(1); }}><option value="">All</option>{statuses.map(value => <option key={value}>{value}</option>)}</select></label><label>Country<select value={countryCode} onChange={event => { setCountryCode(event.target.value); setPage(1); }}><option value="">All accessible countries</option>{session.user.countries.map(value => <option key={value}>{value}</option>)}</select></label></div>
    {error && <p className="error">{error}</p>}
    <table><thead><tr><th>Title</th><th>Country</th><th>Status</th><th>Updated</th><th>Action</th></tr></thead><tbody>
      {list.items.map(item => <tr key={item.id}><td>{item.title}</td><td>{item.countryCode}</td><td>{item.status}</td><td>{formatDate(item.updatedAt)}</td><td><button onClick={() => setView({ kind: "detail", id: item.id })}>Open</button></td></tr>)}
      {!list.items.length && <tr><td colSpan={5}>No submissions found.</td></tr>}
    </tbody></table>
    <footer><button disabled={page === 1} onClick={() => setPage(value => value - 1)}>Previous</button><span>Page {page} of {lastPage} ({list.totalCount} total)</span><button disabled={page >= lastPage} onClick={() => setPage(value => value + 1)}>Next</button></footer>
  </main>;
}

function Login({ busy, error, onLogin }: { busy: boolean; error: string; onLogin: (email: string, password: string) => Promise<void> }) {
  const [email, setEmail] = useState("editor.no@example.test");
  const [password, setPassword] = useState("Passw0rd!dev");
  const submit = (event: FormEvent) => { event.preventDefault(); void onLogin(email, password); };
  return <main className="login"><h1>Country Documents</h1><form onSubmit={submit}><label>Email<input required type="email" value={email} onChange={event => setEmail(event.target.value)} /></label><label>Password<input required type="password" value={password} onChange={event => setPassword(event.target.value)} /></label><button disabled={busy}>{busy ? "Signing in..." : "Sign in"}</button>{error && <p className="error">{error}</p>}</form></main>;
}

function CreateSubmission({ token, countries, onCreated, onCancel }: { token: string; countries: string[]; onCreated: (item: Submission) => void; onCancel: () => void }) {
  const [countryCode, setCountryCode] = useState(countries[0] ?? "");
  const [title, setTitle] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const submit = async (event: FormEvent) => {
    event.preventDefault(); setBusy(true);
    try { onCreated(await api.create(token, countryCode, title)); }
    catch (reason) { setError(message(reason)); }
    finally { setBusy(false); }
  };
  return <main><header><button onClick={onCancel}>Back to list</button><h1>New submission</h1></header><form onSubmit={submit}><label>Country<select value={countryCode} onChange={event => setCountryCode(event.target.value)}>{countries.map(value => <option key={value}>{value}</option>)}</select></label><label>Title<input required maxLength={200} value={title} onChange={event => setTitle(event.target.value)} /></label><button disabled={!countryCode || busy}>{busy ? "Creating..." : "Create draft"}</button>{error && <p className="error">{error}</p>}</form></main>;
}

function Detail({ token, user, id, onBack }: { token: string; user: Session["user"]; id: string; onBack: () => void }) {
  const [submission, setSubmission] = useState<Submission>();
  const [attempts, setAttempts] = useState<Attempt[]>([]);
  const [audit, setAudit] = useState<AuditEvent[]>([]);
  const [reviewers, setReviewers] = useState<UserSummary[]>([]);
  const [recipients, setRecipients] = useState<Recipient[]>([]);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState(false);
  const load = async () => {
    try {
      const item = await api.submission(token, id);
      const [attemptItems, auditItems] = await Promise.all([api.attempts(token, id), api.audit(token, id)]);
      setSubmission(item); setAttempts(attemptItems); setAudit(auditItems);
      setReviewers(user.role === "Editor" && (item.status === "Draft" || item.status === "Returned") ? await api.reviewers(token, item.countryCode) : []);
      setRecipients(user.role === "Editor" && item.status === "Approved" ? await api.recipients(token, item.countryCode) : []);
      setError(""); setNotice("");
    } catch (reason) { setError(message(reason)); }
  };
  useEffect(() => { void load(); }, [id]);
  const action = async (label: string, run: () => Promise<unknown>) => { setBusy(true); try { await run(); await load(); setNotice(`${label} succeeded.`); } catch (reason) { setError(message(reason)); } finally { setBusy(false); } };
  if (!submission) return <main><button onClick={onBack}>Back</button><p>{error || "Loading..."}</p></main>;
  const assigned = submission.currentAttempt?.reviewerId === user.id;
  return <main>
    <header><button onClick={onBack}>Back to list</button><h1>{submission.title}</h1><span>{submission.countryCode} · {submission.status}</span></header>
    {error && <p className="error">{error}</p>}
    {notice && <p className="notice">{notice}</p>}
    <div className="workflow">
      <section><h2>1. Document</h2>{user.role === "Editor" && (submission.status === "Draft" || submission.status === "Returned") ? <DocumentUpload token={token} submission={submission} busy={busy} action={action} /> : <p>{user.role !== "Editor" ? "Only Editors can upload a draft document." : `Document changes are unavailable while status is ${submission.status}.`}</p>}</section>
      <section><h2>2. Review</h2>{user.role === "Editor" && (submission.status === "Draft" || submission.status === "Returned") ? <SubmitForReview token={token} submission={submission} reviewers={reviewers} busy={busy} action={action} /> : submission.status === "PendingReview" && user.role === "Reviewer" && assigned ? <ReviewerDecision token={token} submission={submission} busy={busy} action={action} /> : <p>{submission.status === "PendingReview" ? "This submission is awaiting its assigned reviewer." : submission.status === "Approved" || submission.status === "Distributed" ? "Review is complete." : "Upload a draft, then submit it for review."}</p>}</section>
      <section><h2>3. Distribution</h2>{user.role === "Editor" && submission.status === "Approved" ? <Distribution token={token} submission={submission} recipients={recipients} busy={busy} action={action} /> : <p>{user.role !== "Editor" ? "Only Editors can record distribution." : submission.status === "Distributed" ? "Distribution is complete." : "Distribution becomes available after approval."}</p>}</section>
    </div>
    <section><h2>Attempts and snapshots</h2><table><thead><tr><th>#</th><th>Outcome</th><th>Comment</th><th>Snapshot</th></tr></thead><tbody>{attempts.map(item => <tr key={item.id}><td>{item.attemptNo}</td><td>{item.outcome}</td><td>{item.comment ?? "-"}</td><td><span>{item.snapshot.fileName}</span><button onClick={() => void api.download(token, id, item.snapshot.id).then(() => setNotice("Download started.")).catch(reason => setError(message(reason)))}>Download snapshot</button></td></tr>)}{!attempts.length && <tr><td colSpan={4}>No snapshots yet. A snapshot is created when an Editor submits for review.</td></tr>}</tbody></table></section>
    <section><h2>Audit trail</h2><ul>{audit.map(item => <li key={item.id}>{formatDate(item.timestamp)} - {item.action} ({item.fromStatus ?? "-"} to {item.toStatus ?? "-"})</li>)}</ul></section>
  </main>;
}

function DocumentUpload({ token, submission, busy, action }: { token: string; submission: Submission; busy: boolean; action: (label: string, run: () => Promise<unknown>) => Promise<void> }) {
  const [file, setFile] = useState<File>();
  return <><label>PDF or DOCX file<input type="file" accept=".pdf,.docx,application/pdf,application/vnd.openxmlformats-officedocument.wordprocessingml.document" onChange={event => setFile(event.target.files?.[0])} /></label>{file && <p>Selected: {file.name}</p>}<button disabled={!file || busy} onClick={() => file && void action("Document upload", () => api.upload(token, submission.id, file))}>Upload PDF/DOCX</button></>;
}

function SubmitForReview({ token, submission, reviewers, busy, action }: { token: string; submission: Submission; reviewers: UserSummary[]; busy: boolean; action: (label: string, run: () => Promise<unknown>) => Promise<void> }) {
  const [reviewer, setReviewer] = useState("");
  return <><label>Reviewer<select value={reviewer} onChange={event => setReviewer(event.target.value)}><option value="">Select reviewer</option>{reviewers.map(item => <option key={item.id} value={item.id}>{item.name} ({item.email})</option>)}</select></label><button disabled={!reviewer || busy} onClick={() => void action("Submission", () => api.submit(token, submission.id, reviewer))}>Submit for review</button></>;
}

function ReviewerDecision({ token, submission, busy, action }: { token: string; submission: Submission; busy: boolean; action: (label: string, run: () => Promise<unknown>) => Promise<void> }) {
  const [comment, setComment] = useState("");
  return <><label>Comment<textarea maxLength={2000} value={comment} onChange={event => setComment(event.target.value)} /></label><button disabled={busy} onClick={() => void action("Approval", () => api.approve(token, submission.id, comment))}>Approve</button><button disabled={!comment.trim() || busy} onClick={() => void action("Return", () => api.return(token, submission.id, comment))}>Return</button></>;
}

function Distribution({ token, submission, recipients, busy, action }: { token: string; submission: Submission; recipients: Recipient[]; busy: boolean; action: (label: string, run: () => Promise<unknown>) => Promise<void> }) {
  const [recipient, setRecipient] = useState("");
  return <><label>Recipient<select value={recipient} onChange={event => setRecipient(event.target.value)}><option value="">Select recipient</option>{recipients.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label><button disabled={!recipient || busy} onClick={() => void action("Distribution", () => api.distribute(token, submission.id, recipient))}>Distribute</button></>;
}

const message = (reason: unknown) => reason instanceof Error ? reason.message : "Request failed.";
const formatDate = (value: string) => new Date(value).toLocaleString();
