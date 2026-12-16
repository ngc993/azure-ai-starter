import { Bot, Briefcase, Code2, Compass, GitBranch, Globe, Headphones, Lightbulb, Shield, Sparkles, type LucideIcon } from 'lucide-react'

export const agentIcons: { id: string; label: string; icon: LucideIcon }[] = [
  { id: 'bot', label: 'Assistant', icon: Bot },
  { id: 'briefcase', label: 'Work', icon: Briefcase },
  { id: 'code', label: 'Code', icon: Code2 },
  { id: 'compass', label: 'Explore', icon: Compass },
  { id: 'globe', label: 'Global', icon: Globe },
  { id: 'lightbulb', label: 'Ideas', icon: Lightbulb },
  { id: 'shield', label: 'Security', icon: Shield },
  { id: 'sparkles', label: 'Creative', icon: Sparkles },
  { id: 'headphones', label: 'Support', icon: Headphones },
  { id: 'branch', label: 'Routing', icon: GitBranch },
]

export function AgentIcon({ name, size = 19 }: { name?: string | null; size?: number }) {
  const Icon = agentIcons.find((option) => option.id === name)?.icon ?? Bot
  return <Icon size={size} aria-hidden="true" />
}
