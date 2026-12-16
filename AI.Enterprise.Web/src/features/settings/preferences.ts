import type { Mode } from '../../shared/types'

export type MotionPreference = 'system' | 'full' | 'reduced'
export type UserPreferenceValues = { defaultMode: Mode; motion: MotionPreference }
export type UserPreferenceUpdate = Partial<UserPreferenceValues>

export function parseUserPreferences(value: unknown): UserPreferenceValues {
  if (!value || typeof value !== 'object') throw new Error('Invalid preference response.')
  const data = value as Record<string, unknown>
  if ((data.defaultMode !== 'work' && data.defaultMode !== 'personal') ||
      (data.motion !== 'system' && data.motion !== 'full' && data.motion !== 'reduced'))
    throw new Error('Invalid preference response.')
  return { defaultMode: data.defaultMode, motion: data.motion }
}
