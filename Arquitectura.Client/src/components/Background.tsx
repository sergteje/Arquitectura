interface BackgroundProps {
  children: React.ReactNode
  className?: string
  centered?: boolean
}

export function Background({ children, className = '', centered = false }: BackgroundProps) {
  return (
    <div className={`relative flex min-h-dvh bg-background text-foreground ${centered ? 'items-center justify-center' : ''} ${className}`}>
      <div className="relative w-full">
        {children}
      </div>
    </div>
  )
}
