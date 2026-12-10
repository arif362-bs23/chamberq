// Angular's service worker does caching, updates, showing pushes and notification clicks.
importScripts('./ngsw-worker.js');

// Added: tell the server a push was shown, which stops the SMS escalation for "you are called".
self.addEventListener('push', (event) => {
  let id;
  try {
    id = event.data && event.data.json().notification.data.notificationId;
  } catch {
    return; // not a ChamberQ payload
  }
  if (typeof id === 'string' && /^[0-9a-f-]{36}$/i.test(id)) {
    event.waitUntil(
      fetch(`/api/notifications/${id}/ack`, { method: 'POST', credentials: 'same-origin' }).catch(() => undefined),
    );
  }
});
