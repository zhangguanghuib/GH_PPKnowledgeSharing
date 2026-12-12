import { useEffect, useRef, useState } from 'react'
import { Office365UsersService } from '../generated/services/Office365UsersService'
import { directReports, errorMessage, findLeader, fullName, loadProfile } from './directory'
import type { Person } from './directory'
import './App.css'

const directory = Office365UsersService

function Icon({ name }: { name: 'branch' | 'arrow' | 'close' | 'refresh' | 'person' }) {
  const paths = {
    branch: 'M12 3v6M5 21v-6h14v6M12 15V9M8 3h8v6H8zM2 21h6M16 21h6',
    arrow: 'M5 12h14m-6-6 6 6-6 6',
    close: 'm6 6 12 12M6 18 18 6',
    refresh: 'M20 7v5h-5M4 17v-5h5M6.1 7a7 7 0 0 1 11.6-2L20 8M4 16l2.3 3A7 7 0 0 0 18 17',
    person: 'M16 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0ZM4 21v-2a8 8 0 0 1 16 0v2',
  }
  return <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={paths[name]} /></svg>
}

function Avatar({ user, large = false }: { user: Person; large?: boolean }) {
  const initials = fullName(user).split(/\s+/).slice(0, 2).map((part) => part[0]).join('').toUpperCase()
  const tone = [...user.id].reduce((sum, char) => sum + char.charCodeAt(0), 0) % 4
  return <span aria-hidden="true" className={`avatar tone-${tone}${large ? ' avatar-large' : ''}`}>{initials}</span>
}

function ProfilePanel({ user, onClose }: { user: Person; onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [profile, setProfile] = useState<Person | null>(null)
  const [error, setError] = useState('')
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    return () => element?.close()
  }, [])

  useEffect(() => {
    let active = true
    loadProfile(directory, user.id).then(
      (data) => { if (active) setProfile(data) },
      (reason: unknown) => { if (active) setError(errorMessage(reason)) },
    )
    return () => { active = false }
  }, [user.id, attempt])

  const displayed = profile ?? user
  const email = profile?.mail || profile?.userPrincipalName
  const phones = [...new Set([...(profile?.businessPhones ?? []), profile?.mobilePhone].filter((phone): phone is string => Boolean(phone?.trim())))]

  return (
    <dialog ref={dialog} className="profile-panel" aria-labelledby="profile-name" onCancel={onClose} onKeyDown={(event) => { if (event.key === 'Escape') { event.preventDefault(); onClose() } }} onClick={(event) => { if (event.target === event.currentTarget) onClose() }}>
      <div className="profile-inner">
        <div className="panel-heading">
          <span className="eyebrow">THE PERSON BEHIND THE ROLE</span>
          <button type="button" className="icon-button" aria-label="Close profile" onClick={onClose} autoFocus><Icon name="close" /></button>
        </div>
        <Avatar user={displayed} large />
        <h2 id="profile-name">{fullName(displayed)}</h2>
        <p className="profile-title">{displayed.jobTitle || 'Title not provided'}</p>
        <span className="source-tag">Microsoft Entra directory</span>
        {!profile && !error && <p role="status" className="profile-status">Loading full profile...</p>}
        {error && <div role="alert" className="error-box"><strong>Could not load this profile</strong><p>{error}</p><button type="button" onClick={() => { setError(''); setAttempt((value) => value + 1) }}>Try again</button></div>}
        {profile && (
          <dl className="profile-details">
            <div><dt>Full name</dt><dd>{fullName(profile)}</dd></div>
            <div><dt>Job title</dt><dd>{profile.jobTitle || 'Not provided'}</dd></div>
            <div><dt>Work location</dt><dd>{profile.officeLocation || 'Not provided'}</dd></div>
            <div><dt>Email address</dt><dd>{email ? <a href={`mailto:${email}`}>{email}</a> : 'Not provided'}</dd></div>
            <div><dt>Phone number</dt><dd>{phones.length ? phones.map((phone) => <a className="phone-link" key={phone} href={`tel:${phone.replace(/[^\d+*#,;]/g, '')}`}>{phone}</a>) : 'Not provided'}</dd></div>
            <div><dt>Department</dt><dd>{profile.department || 'Not provided'}</dd></div>
          </dl>
        )}
        <p className="panel-footnote">Profile information is maintained by your organization. Missing something? Contact your directory administrator.</p>
      </div>
    </dialog>
  )
}

interface TreeNodeProps {
  user: Person
  ancestors: Person[]
  path: Person[]
  teams: Record<string, Person[]>
  pending: string | null
  onSelect: (user: Person, ancestors: Person[]) => void
  onProfile: (user: Person) => void
}

function TreeNode({ user, ancestors, path, teams, pending, onSelect, onProfile }: TreeNodeProps) {
  const level = ancestors.length
  const expanded = path[level]?.id === user.id
  const reports = expanded ? teams[user.id] : undefined
  const loading = pending === user.id

  return (
    <li className="tree-node">
      <article className={`person-card${expanded ? ' is-selected' : ''}${level === 0 ? ' leader-card' : ''}`} aria-label={fullName(user)}>
        <div className="card-kicker"><span>{level === 0 ? 'ORGANIZATION LEADER' : user.department || `LEVEL ${level + 1}`}</span><span className="level-number">{String(level + 1).padStart(2, '0')}</span></div>
        <button type="button" className="person-select" aria-label={`Show direct reports for ${fullName(user)}`} aria-expanded={expanded} aria-busy={loading} onClick={() => onSelect(user, ancestors)}>
          <Avatar user={user} />
          <span className="person-summary"><strong>{fullName(user)}</strong><span>{user.jobTitle || 'Title not provided'}</span></span>
        </button>
        <div className="card-location"><span className="location-dot" />{user.officeLocation || 'Location not provided'}</div>
        <div className="card-actions">
          <button type="button" className="profile-button" aria-label={`View profile of ${fullName(user)}`} onClick={() => onProfile(user)}>View profile <Icon name="arrow" /></button>
          <button type="button" className="reports-button" aria-label={`Show direct reports for ${fullName(user)}`} aria-expanded={expanded} onClick={() => onSelect(user, ancestors)}>
            <Icon name="branch" /><span>{loading ? 'Loading...' : reports ? `${reports.length} ${reports.length === 1 ? 'report' : 'reports'}` : 'Explore'}</span>
          </button>
        </div>
      </article>
      {reports && (reports.length ? (
        <ul className="tree-children" aria-label={`Direct reports of ${fullName(user)}`}>
          {reports.map((report) => <TreeNode key={report.id} user={report} ancestors={[...ancestors, user]} path={path} teams={teams} pending={pending} onSelect={onSelect} onProfile={onProfile} />)}
        </ul>
      ) : <div className="branch-end"><span />No direct reports</div>)}
    </li>
  )
}

function App() {
  const [root, setRoot] = useState<Person | null>(null)
  const [path, setPath] = useState<Person[]>([])
  const [teams, setTeams] = useState<Record<string, Person[]>>({})
  const [pending, setPending] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [profile, setProfile] = useState<Person | null>(null)
  const [revision, setRevision] = useState(0)
  const request = useRef(0)
  const viewport = useRef<HTMLDivElement>(null)

  useEffect(() => {
    const container = viewport.current
    const selected = container?.querySelectorAll<HTMLElement>('.person-card.is-selected')
    const card = selected?.[selected.length - 1]
    if (!container || !card) return
    const bounds = container.getBoundingClientRect()
    const cardBounds = card.getBoundingClientRect()
    container.scrollLeft += cardBounds.left - bounds.left - (container.clientWidth - cardBounds.width) / 2
  }, [path])

  useEffect(() => {
    let active = true
    async function initialize() {
      try {
        const leader = await findLeader(directory)
        const reports = await directReports(directory, leader.id)
        if (active) {
          setRoot(leader)
          setTeams({ [leader.id]: reports })
          setPath([leader])
        }
      } catch (reason) {
        if (active) setError(errorMessage(reason))
      } finally {
        if (active) setLoading(false)
      }
    }
    void initialize()
    return () => { active = false; request.current += 1 }
  }, [revision])

  async function selectPerson(user: Person, ancestors: Person[]) {
    const token = ++request.current
    setPending(user.id)
    setError('')
    try {
      const reports = await directReports(directory, user.id)
      if (reports.some((report) => [...ancestors, user].some((ancestor) => ancestor.id === report.id))) {
        throw new Error('A circular reporting relationship was found. Ask your administrator to check Microsoft Entra.')
      }
      if (token === request.current) {
        setTeams((current) => ({ ...current, [user.id]: reports }))
        setPath([...ancestors, user])
      }
    } catch (reason) {
      if (token === request.current) setError(errorMessage(reason))
    } finally {
      if (token === request.current) setPending(null)
    }
  }

  function refresh() {
    request.current += 1
    setPending(null)
    setError('')
    setLoading(true)
    setRoot(null)
    setPath([])
    setTeams({})
    setRevision((value) => value + 1)
  }

  const visiblePeople = root ? 1 + path.reduce((count, user) => count + (teams[user.id]?.length ?? 0), 0) : 0
  const layers = path.length + (path.length && teams[path[path.length - 1].id]?.length ? 1 : 0)

  return (
    <div className="app-shell">
      <header className="app-header">
        <a className="wordmark" href="#main"><span className="brand-icon"><Icon name="branch" /></span>people<span className="wordmark-light"> / atlas</span></a>
        <span className="header-section">ORGANIZATION EXPLORER</span>
        <span className="connection-badge"><span className={root ? 'status-dot ready' : 'status-dot'} />{root ? 'Directory connected' : 'Microsoft Entra'}</span>
      </header>
      <main id="main">
        <section className="intro">
          <div><div className="eyebrow"><span className="tiny-line" /> A LITTLE CONTEXT. A LOT OF CONNECTION.</div><h1>Your people.<br /><em>The bigger picture.</em></h1><p>Discover how your organization fits together.<br className="desktop-break" /> Follow a branch. Find a colleague. Make a connection.</p></div>
          <div className="intro-note"><span className="note-number">01 /</span><Icon name="branch" /><p>Every connection<br />starts with a person.</p><span className="note-caption">YOUR ORGANIZATION, MAPPED.</span></div>
        </section>
        <section className="explorer" aria-labelledby="explorer-title">
          <div className="explorer-toolbar">
            <div className="explorer-title"><span className="small-icon"><Icon name="branch" /></span><div><h2 id="explorer-title">Organization tree</h2><p>Select a person to reveal their direct reports.</p></div></div>
            <div className="toolbar-actions">
              <button type="button" className="quiet-button" disabled={!root || loading || Boolean(pending) || path.length <= 1} onClick={() => { if (root) { request.current += 1; setPath([root]); setError('') } }}>Back to the top</button>
              <button type="button" className="refresh-button" disabled={loading} onClick={refresh}><Icon name="refresh" />Refresh</button>
            </div>
          </div>
          {root && <nav className="breadcrumbs" aria-label="Expanded reporting path"><span>EXPLORING</span>{path.map((user, index) => <span className="breadcrumb-item" key={user.id}>{index > 0 && <span aria-hidden="true">/</span>}<button type="button" aria-current={index === path.length - 1 ? 'location' : undefined} onClick={() => void selectPerson(user, path.slice(0, index))}>{fullName(user)}</button></span>)}</nav>}
          {error && <div role="alert" className="error-box tree-error"><strong>{root ? 'Could not expand this branch' : 'Could not load the organization'}</strong><p>{error}</p><button type="button" onClick={refresh}>{root ? 'Reload organization' : 'Try again'}</button></div>}
          <div ref={viewport} className="tree-viewport" tabIndex={0} role="region" aria-label="Organization hierarchy. Scroll horizontally to explore wide teams." aria-busy={loading || Boolean(pending)}>
            {loading ? <div className="empty-state" role="status"><span className="loading-orbit"><Icon name="branch" /></span><h3>Finding your bigger picture</h3><p>Following your reporting line in Microsoft Entra...</p></div> : root ? (
              <div className="tree-canvas"><ul className="tree-root"><TreeNode user={root} ancestors={[]} path={path} teams={teams} pending={pending} onSelect={(user, ancestors) => void selectPerson(user, ancestors)} onProfile={setProfile} /></ul></div>
            ) : <div className="empty-state"><Icon name="person" /><h3>Your organization belongs here</h3><p>Connect to your directory to explore real reporting relationships.</p></div>}
          </div>
          <div className="explorer-footer"><span><span className="legend-dot" />{root ? `${layers} ${layers === 1 ? 'layer' : 'layers'} / ${visiblePeople} ${visiblePeople === 1 ? 'person' : 'people'} in view` : 'Live directory data. No sample people.'}</span><span role="status">{pending ? 'Loading direct reports...' : 'Select a person to grow the tree'}</span></div>
        </section>
        <footer className="page-footer"><span>GOOD TO KNOW</span><p>Your tree follows the manager relationships recorded in Microsoft Entra. The top person is the highest recorded manager in your reporting chain.</p><span className="footer-mark" aria-hidden="true">p/a</span></footer>
      </main>
      {profile && <ProfilePanel key={profile.id} user={profile} onClose={() => setProfile(null)} />}
    </div>
  )
}

export default App
