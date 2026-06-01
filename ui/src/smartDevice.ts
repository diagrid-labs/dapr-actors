// Client for the Smoke Detector service.
//
// The browser talks to the Service project directly (a different origin than the
// Vite dev server), so the base URL is injected by the Aspire AppHost as
// VITE_SERVICE_URL and the Service enables CORS for this origin.
//
// Two transports are used:
//   - REST endpoints (device-manager/*) for commands: add / trigger / clear.
//   - A single SignalR hub (device-manager) for the live state of every detector:
//     join-device-manager returns the current snapshot, and the server pushes a
//     detector-status-update message whenever any detector's state changes.

import * as signalR from '@microsoft/signalr'

const SERVICE_URL = (import.meta.env.VITE_SERVICE_URL ?? '').replace(/\/$/, '')

export interface SmokeDetectorStatus {
  id: string
  location: string
  status: string
}

interface DeviceManagerStatus {
  smokeDetectors: SmokeDetectorStatus[]
}

/** Message name the server uses to push a single detector's new state. */
export const DETECTOR_STATUS_UPDATE = 'detector-status-update'

const endpoint = (path: string) => `${SERVICE_URL}/device-manager${path}`

async function post(path: string, body?: unknown): Promise<Response> {
  const res = await fetch(endpoint(path), {
    method: 'POST',
    headers: body ? { 'content-type': 'application/json' } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  })

  if (!res.ok) {
    throw new Error(`Request to ${path} failed: ${res.status} ${res.statusText}`)
  }

  return res
}

/** Register a new smoke detector and return its initial state. */
export async function addDevice(id: string, location: string): Promise<SmokeDetectorStatus> {
  const res = await post('/device', { id, location })
  return (await res.json()) as SmokeDetectorStatus
}

/** Simulate this detector sensing smoke; the actor cascade alarms every detector. */
export const triggerDevice = (id: string): Promise<Response> => post(`/${id}/trigger`)

/** Clear the alarm on a single detector. */
export const clearDevice = (id: string): Promise<Response> => post(`/${id}/clear`)

/** Alarm every registered detector. */
export const triggerAll = (): Promise<Response> => post('/trigger')

/** Clear the alarm on every registered detector. */
export const clearAll = (): Promise<Response> => post('/clear')

/** Build (but do not start) a connection to the device-manager hub. */
export function createConnection(): signalR.HubConnection {
  return new signalR.HubConnectionBuilder()
    .withUrl(`${SERVICE_URL}/device-manager`)
    .withAutomaticReconnect()
    .build()
}

/** Join the device-manager group and return the current snapshot of all detectors. */
export async function joinDeviceManager(
  connection: signalR.HubConnection,
): Promise<SmokeDetectorStatus[]> {
  const status = await connection.invoke<DeviceManagerStatus>('join-device-manager')
  return status.smokeDetectors
}
