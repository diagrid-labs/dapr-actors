/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** Base URL of the Service API + SignalR hub, injected by the Aspire AppHost. */
  readonly VITE_SERVICE_URL?: string
}

interface ImportMeta {
  readonly env: ImportMetaEnv
}
