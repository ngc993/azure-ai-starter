import { LoaderCircle } from 'lucide-react'
import './loading-state.css'

type LoadingStateProps = {
  label: string
  variant?: 'inline' | 'panel'
  className?: string
}

export function LoadingState({ label, variant = 'inline', className = '' }: LoadingStateProps) {
  return <div className={`loading-state loading-state--${variant} ${className}`} role="status" aria-live="polite">
    <LoaderCircle className="loading-state__icon" size={variant === 'panel' ? 22 : 16} aria-hidden="true" />
    <span>{label}</span>
  </div>
}
