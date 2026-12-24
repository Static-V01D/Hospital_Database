// The signed-in account and what it may do. Kept apart from session.jsx so any component can
// read it without importing the access screens.
import { createContext, useCallback, useContext } from 'react'
import { allows } from '../auth.js'

export const AccountCtx = createContext({ nombre: '', rol: null })
export const useAccount = () => useContext(AccountCtx)

// const can = useCan(); can('citas')
export const useCan = () => {
  const { rol } = useAccount()
  return useCallback((permission) => allows(rol, permission), [rol])
}
