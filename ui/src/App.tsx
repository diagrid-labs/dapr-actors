import { useEffect, useState } from 'react'
import {
  addDevice,
  clearAll,
  clearDevice,
  createConnection,
  DETECTOR_STATUS_UPDATE,
  joinDeviceManager,
  triggerAll,
  triggerDevice,
  type SmokeDetectorStatus,
} from './smartDevice'

function upsert(
  devices: SmokeDetectorStatus[],
  update: SmokeDetectorStatus,
): SmokeDetectorStatus[] {
  const exists = devices.some((device) => device.id === update.id)
  return exists
    ? devices.map((device) => (device.id === update.id ? update : device))
    : [...devices, update]
}

function App() {
  const [location, setLocation] = useState('')
  const [devices, setDevices] = useState<SmokeDetectorStatus[]>([])
  const [creating, setCreating] = useState(false)
  const [connected, setConnected] = useState(false)

  // One SignalR connection drives every detector's live state. join-device-manager
  // gives us the current snapshot; detector-status-update keeps it in sync after that.
  useEffect(() => {
    const connection = createConnection()
    let active = true

    connection.on(DETECTOR_STATUS_UPDATE, (update: SmokeDetectorStatus) => {
      setDevices((current) => upsert(current, update))
    })
    connection.onreconnected(() => setConnected(true))
    connection.onreconnecting(() => setConnected(false))
    connection.onclose(() => setConnected(false))

    connection
      .start()
      .then(() => joinDeviceManager(connection))
      .then((snapshot) => {
        if (!active) return
        setConnected(true)
        setDevices(snapshot)
      })
      .catch((error) => console.error('Failed to connect to the device manager hub', error))

    return () => {
      active = false
      void connection.stop()
    }
  }, [])

  async function handleCreate(event: React.FormEvent) {
    event.preventDefault()
    const trimmed = location.trim()
    if (!trimmed || creating) return

    setCreating(true)
    try {
      // IDs were "1", "2", ... in the old Client demo; keep that scheme.
      const id = String(devices.length + 1)
      const device = await addDevice(id, trimmed)
      setDevices((current) => upsert(current, device))
      setLocation('')
    } finally {
      setCreating(false)
    }
  }

  const anyAlarming = devices.some((device) => device.status === 'alarm')

  return (
    <div className="min-h-svh bg-slate-50 text-slate-900">
      <div className="mx-auto max-w-2xl px-6 py-12">
        <header className="mb-8 flex items-start justify-between gap-4">
          <div>
            <h1 className="text-3xl font-semibold tracking-tight">Dapr Actors</h1>
            <p className="mt-1 text-slate-500">
              Create a smoke detector actor for each location you want to monitor.
            </p>
          </div>
          <span
            className={`mt-1 shrink-0 rounded-full px-3 py-1 text-sm font-medium ${
              connected
                ? 'bg-emerald-50 text-emerald-700'
                : 'bg-slate-100 text-slate-500'
            }`}
            title="SignalR hub connection"
          >
            {connected ? 'Live' : 'Connecting…'}
          </span>
        </header>

        {!connected ? (
          <p className="rounded-xl border border-dashed border-slate-300 px-4 py-10 text-center text-slate-400">
            Waiting for connection…
          </p>
        ) : (
          <>
        <form
          onSubmit={handleCreate}
          className="mb-6 flex gap-3 rounded-xl border border-slate-200 bg-white p-4 shadow-sm"
        >
          <input
            type="text"
            value={location}
            onChange={(event) => setLocation(event.target.value)}
            placeholder="Location (e.g. First Floor)"
            className="flex-1 rounded-lg border border-slate-300 px-3 py-2 outline-none focus:border-violet-500 focus:ring-2 focus:ring-violet-200"
          />
          <button
            type="submit"
            disabled={creating || !location.trim()}
            className="rounded-lg bg-violet-600 px-4 py-2 font-medium text-white transition hover:bg-violet-700 disabled:cursor-not-allowed disabled:opacity-50"
          >
            {creating ? 'Creating…' : 'Create detector'}
          </button>
        </form>

        {devices.length > 0 && (
          <div className="mb-6 flex gap-3">
            <button
              onClick={() => void triggerAll()}
              className="rounded-lg bg-red-600 px-4 py-2 font-medium text-white transition hover:bg-red-700"
            >
              Trigger all
            </button>
            <button
              onClick={() => void clearAll()}
              disabled={!anyAlarming}
              className="rounded-lg border border-slate-300 bg-white px-4 py-2 font-medium text-slate-700 transition hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-50"
            >
              Clear all
            </button>
          </div>
        )}

        {devices.length === 0 ? (
          <p className="rounded-xl border border-dashed border-slate-300 px-4 py-10 text-center text-slate-400">
            No smoke detectors yet. Add one above.
          </p>
        ) : (
          <ul className="space-y-3">
            {devices.map((device) => {
              const alarming = device.status === 'alarm'
              return (
                <li
                  key={device.id}
                  className={`flex items-center justify-between rounded-xl border bg-white px-4 py-3 shadow-sm transition ${
                    alarming ? 'border-red-300 ring-2 ring-red-200' : 'border-slate-200'
                  }`}
                >
                  <div>
                    <p className="font-medium">{device.location}</p>
                    <p className="text-sm text-slate-500">Device {device.id}</p>
                  </div>
                  <div className="flex items-center gap-3">
                    <span
                      className={`rounded-full px-3 py-1 text-sm font-medium ${
                        alarming
                          ? 'bg-red-50 text-red-700'
                          : 'bg-emerald-50 text-emerald-700'
                      }`}
                    >
                      {device.status}
                    </span>
                    {alarming ? (
                      <button
                        onClick={() => void clearDevice(device.id)}
                        className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 transition hover:bg-slate-50"
                      >
                        Clear
                      </button>
                    ) : (
                      <button
                        onClick={() => void triggerDevice(device.id)}
                        className="rounded-lg bg-red-600 px-3 py-1.5 text-sm font-medium text-white transition hover:bg-red-700"
                      >
                        Trigger
                      </button>
                    )}
                  </div>
                </li>
              )
            })}
          </ul>
        )}
          </>
        )}
      </div>
    </div>
  )
}

export default App
