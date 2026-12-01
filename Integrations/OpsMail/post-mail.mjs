export async function postMailWithRetry(url, request) {
  // getRandomValues is available on intranet HTTP as well as HTTPS.
  const key = Array.from(crypto.getRandomValues(new Uint8Array(16)), byte => byte.toString(16).padStart(2, '0')).join('');
  const attempts = 3;
  const deadline = Date.now() + 60000;
  for (let attempt = 1; attempt <= attempts; attempt++) {
    if (Date.now() >= deadline) throw new Error('邮件发送等待超时');
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 10000);
    let delay = attempt * 500;
    try {
      const response = await fetch(url, {
        ...request,
        headers: { ...request.headers, 'Idempotency-Key': key },
        signal: controller.signal
      });
      const canRetry = attempt < attempts && [408, 429, 500, 502, 503, 504].includes(response.status);
      const retryAfter = response.headers.get('Retry-After');
      if (retryAfter) {
        const wait = /^\d+$/.test(retryAfter) ? Number(retryAfter) * 1000 : Date.parse(retryAfter) - Date.now();
        if (Number.isFinite(wait)) delay = Math.max(delay, wait);
      }
      if (!canRetry || delay > 10000) {
        const body = response.ok ? await response.json() : await response.json().catch(() => ({}));
        return { response, body };
      }
      response.body?.cancel().catch(() => {});
    } catch (error) {
      if (attempt === attempts) {
        if (controller.signal.aborted) throw new Error('邮件发送等待超时');
        throw error;
      }
    } finally {
      clearTimeout(timeout);
    }
    await new Promise(resolve => setTimeout(resolve, delay));
  }
}
