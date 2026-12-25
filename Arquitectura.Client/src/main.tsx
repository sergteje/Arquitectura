import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { SessionQueryProvider } from './components/SessionQueryProvider'
import { ThemeProvider } from './components/ThemeProvider'
import './index.css'
import App from './App.tsx'

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ThemeProvider>
      <SessionQueryProvider>
        <App />
      </SessionQueryProvider>
    </ThemeProvider>
  </StrictMode>,
)