import forge from 'node-forge';

const SESSION_ID_KEY = 'doc_enc_session';
const SESSION_KEY_KEY = 'doc_enc_key';
const PUBLIC_KEY_URL = '/api/crypto/public-key';
const SESSION_URL = '/api/crypto/session';

let session = null;
let bootstrapPromise = null;

export function encryptBytes(plaintext, key) {
  const iv = forge.random.getBytesSync(12);
  const cipher = forge.cipher.createCipher('AES-GCM', key);
  cipher.start({ iv, tagLength: 128 });
  cipher.update(forge.util.createBuffer(plaintext, 'raw'));
  if (!cipher.finish()) throw new Error('加密失败');
  const tag = cipher.mode.tag.getBytes();
  return forge.util.encode64(iv + cipher.output.getBytes() + tag);
}

export function decryptBytes(payload, key) {
  const raw = forge.util.decode64(payload);
  if (raw.length < 28) throw new Error('密文长度无效');
  const iv = raw.slice(0, 12);
  const tag = forge.util.createBuffer(raw.slice(-16), 'raw');
  const ciphertext = raw.slice(12, -16);
  const decipher = forge.cipher.createDecipher('AES-GCM', key);
  decipher.start({ iv, tagLength: 128, tag });
  decipher.update(forge.util.createBuffer(ciphertext, 'raw'));
  if (!decipher.finish()) throw new Error('解密失败或数据被篡改');
  return decipher.output.getBytes();
}

export function encryptText(text, key) {
  return encryptBytes(forge.util.encodeUtf8(text), key);
}

export function decryptText(payload, key) {
  return forge.util.decodeUtf8(decryptBytes(payload, key));
}

export function currentSession() {
  return session;
}

export function resetSession() {
  session = null;
  sessionStorage.removeItem(SESSION_ID_KEY);
  sessionStorage.removeItem(SESSION_KEY_KEY);
}

async function bootstrapSession() {
  const keyResponse = await fetch(PUBLIC_KEY_URL);
  if (!keyResponse.ok) throw new Error('无法获取加密公钥');
  const publicKeyInfo = await keyResponse.json();

  const publicKey = forge.pki.publicKeyFromPem(publicKeyInfo.publicKey);
  const key = forge.random.getBytesSync(32);
  const encryptedKey = publicKey.encrypt(key, 'RSA-OAEP', {
    md: forge.md.sha256.create(),
    mgf1: { md: forge.md.sha256.create() }
  });

  const sessionResponse = await fetch(SESSION_URL, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      keyId: publicKeyInfo.keyId,
      encryptedKey: forge.util.encode64(encryptedKey)
    })
  });
  const envelope = await sessionResponse.json().catch(() => null);
  if (!sessionResponse.ok || !envelope?.payload) {
    throw new Error(envelope?.message || '加密会话建立失败');
  }

  const result = JSON.parse(decryptText(envelope.payload, key));
  session = { id: result.sessionId, key };
  sessionStorage.setItem(SESSION_ID_KEY, result.sessionId);
  sessionStorage.setItem(SESSION_KEY_KEY, forge.util.encode64(key));
  return session;
}

export async function ensureSession(force = false) {
  if (!force && session) return session;
  if (!force) {
    const id = sessionStorage.getItem(SESSION_ID_KEY);
    const key = sessionStorage.getItem(SESSION_KEY_KEY);
    if (id && key) {
      session = { id, key: forge.util.decode64(key) };
      return session;
    }
  }
  if (bootstrapPromise) return bootstrapPromise;
  bootstrapPromise = bootstrapSession().finally(() => { bootstrapPromise = null; });
  return bootstrapPromise;
}
