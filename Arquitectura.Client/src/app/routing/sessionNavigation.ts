import { useAuthStore } from '@/modules/auth'

/** An account replacement cannot carry the previous account's routed scope. */
export function observeAccountSwitch(goHome: () => void) {
  return useAuthStore.subscribe((state, previous) => {
    if (state.isAuthenticated && previous.isAuthenticated && state.sessionEpoch !== previous.sessionEpoch)
      goHome()
  })
}
