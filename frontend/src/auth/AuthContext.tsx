import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { ApiError, get, post } from '../api/client'
import type { User } from '../api/types'

import { AuthContext } from './useAuth'

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null)
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    get<User>('/auth/me')
      .then(setUser)
      .catch((e) => {
        if (!(e instanceof ApiError && e.status === 401)) console.error(e)
      })
      .finally(() => setLoading(false))
  }, [])

  const login = useCallback(async (email: string, password: string) => {
    setUser(await post<User>('/auth/login', { email, password }))
  }, [])
  const logout = useCallback(async () => {
    await post('/auth/logout')
    setUser(null)
  }, [])

  const value = useMemo(() => ({ user, loading, login, logout, setUser }), [user, loading, login, logout])
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

