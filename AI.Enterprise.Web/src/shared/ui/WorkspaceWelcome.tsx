import { useId } from 'react'
import type { Mode } from '../types'
import './workspace-welcome.css'

export function WorkspaceWelcome({ mode, givenName }: { mode: Mode; givenName?: string | null }) {
  const id = useId().replace(/:/g, '')
  const work = mode === 'work'
  return (
    <div className="workspace-welcome">
      <div className="workspace-welcome-copy">
        <p>{work ? 'Work workspace' : 'Personal workspace'}</p>
        <h2>{work ? 'Let’s get to work' : 'Make time for you'}{givenName ? <>,<br />{givenName}.</> : '.'}</h2>
        <div className="workspace-welcome-description">{work ? 'Turn your goals into progress with focused, AI-powered support.' : 'A calm, creative space to plan, learn, and explore what matters to you.'}</div>
        <span className="workspace-welcome-rule" aria-hidden="true" />
      </div>
      <svg className="workspace-art" viewBox="0 0 400 340" fill="none" aria-hidden="true">
        <defs>
          <linearGradient id={`${id}-solid`} x1="60" y1="70" x2="360" y2="280" gradientUnits="userSpaceOnUse"><stop stopColor="var(--art-light)" /><stop offset=".5" stopColor="var(--art-mid)" /><stop offset="1" stopColor="var(--art-dark)" /></linearGradient>
          <linearGradient id={`${id}-ribbon`} x1="100" y1="50" x2="300" y2="280" gradientUnits="userSpaceOnUse"><stop stopColor="var(--art-dark)" /><stop offset=".48" stopColor="var(--art-light)" /><stop offset=".7" stopColor="var(--art-mid)" /><stop offset="1" stopColor="var(--art-dark)" /></linearGradient>
          <radialGradient id={`${id}-sphere`} cx=".3" cy=".25" r=".75"><stop stopColor="var(--art-light)" /><stop offset="1" stopColor="var(--art-dark)" /></radialGradient>
          <filter id={`${id}-shadow`} x="-50%" y="-100%" width="200%" height="300%"><feGaussianBlur stdDeviation="10" /></filter>
        </defs>
        <ellipse cx="230" cy="304" rx="142" ry="13" fill="var(--art-dark)" opacity=".18" filter={`url(#${id}-shadow)`} />
        {work ? <>
          <path d="M190 -30C360 26 70 80 239 138S352 221 289 244" stroke={`url(#${id}-ribbon)`} strokeWidth="36" />
          <rect x="226" y="128" width="120" height="170" rx="30" fill={`url(#${id}-solid)`} />
          <rect x="250" y="149" width="66" height="125" rx="17" fill="var(--art-dark)" opacity=".28" />
          <rect x="99" y="206" width="89" height="90" rx="14" fill={`url(#${id}-solid)`} />
          <path d="M91 270H224V308H72V289Q72 270 91 270Z" fill={`url(#${id}-solid)`} />
          <rect x="183" y="239" width="74" height="64" rx="10" fill={`url(#${id}-solid)`} />
          <path d="M151 300H327V318H151Q139 318 139 310Q139 300 151 300Z" fill={`url(#${id}-solid)`} />
        </> : <>
          <ellipse cx="241" cy="150" rx="72" ry="112" transform="rotate(36 241 150)" stroke={`url(#${id}-ribbon)`} strokeWidth="43" />
          <circle cx="221" cy="192" r="43" fill={`url(#${id}-sphere)`} />
          <path d="M126 154C38 251 345 239 115 289C63 304 195 328 336 304" stroke={`url(#${id}-ribbon)`} strokeWidth="34" strokeLinecap="round" />
          <circle cx="337" cy="264" r="29" fill={`url(#${id}-sphere)`} />
        </>}
      </svg>
    </div>
  )
}
