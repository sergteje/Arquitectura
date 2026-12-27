import { useUiLocale, t } from '@/lib/uiText'
import { Moon, Sun } from 'lucide-react'
import { useTheme } from '@/lib/theme'
import { Button } from '@/components/ui/button'

export function ThemeToggle() {
  useUiLocale()
  const { setTheme, resolvedTheme } = useTheme()
  const isDark = resolvedTheme === 'dark'
  return <Button variant="outline" size="icon"
    aria-label={t('app.theme')} title={t('app.theme')} aria-pressed={isDark}
    onClick={() => setTheme(isDark ? 'light' : 'dark')}>
    {isDark ? <Moon className="size-4" aria-hidden="true"/> : <Sun className="size-4" aria-hidden="true"/>}
  </Button>
}
