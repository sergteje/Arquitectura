/** Save a verified Blob using the browser; always clean up even if the click fails. */
export function downloadBlob(blob: Blob, fileName: string) {
  const anchor = document.createElement('a')
  const url = URL.createObjectURL(blob)
  anchor.href = url
  anchor.download = fileName
  try {
    document.body.appendChild(anchor)
    anchor.click()
  } finally {
    anchor.remove()
    // Permit the browser to consume the URL before revoking it.
    setTimeout(() => URL.revokeObjectURL(url), 1000)
  }
}
