import crypto from 'crypto';

/**
 * Deriva una clave de 32 bytes para cifrado AES-256-GCM.
 * Usa BIOMETRIC_ENCRYPTION_KEY. En producción es obligatoria: el servidor no arranca sin ella
 * (server/config/productionConfig.js). En desarrollo y pruebas, si falta, se deriva de JWT_SECRET.
 * Ya no hay una clave de respaldo fija (auditoría 2026-11-30, S-09).
 */
function getEncryptionKey() {
  const secret = process.env.BIOMETRIC_ENCRYPTION_KEY
    || (process.env.NODE_ENV !== 'production' ? process.env.JWT_SECRET : null);
  if (!secret) {
    throw new Error('Falta BIOMETRIC_ENCRYPTION_KEY: no se puede cifrar ni descifrar el dato biométrico.');
  }
  return crypto.createHash('sha256').update(secret).digest();
}

/**
 * Cifra un texto usando AES-256-GCM (autenticado).
 * Formato resultante: "ivHex:authTagHex:encryptedHex"
 * @param {string} text
 * @returns {string}
 */
export function encryptText(text) {
  if (!text) return null;
  const key = getEncryptionKey();
  const iv = crypto.randomBytes(12); // 96 bits recomendado para GCM
  const cipher = crypto.createCipheriv('aes-256-gcm', key, iv);

  let encrypted = cipher.update(text, 'utf8', 'hex');
  encrypted += cipher.final('hex');
  const authTag = cipher.getAuthTag().toString('hex');

  return `${iv.toString('hex')}:${authTag}:${encrypted}`;
}

/**
 * Descifra un texto cifrado con AES-256-GCM.
 * Compatible hacia atrás: si el texto es JSON plano (empieza con [ o {), lo retorna tal cual.
 * @param {string} cipherText
 * @returns {string} Texto descifrado o el JSON original
 */
export function decryptText(cipherText) {
  if (!cipherText) return null;
  // Compatibilidad hacia atrás si ya existían datos sin cifrar
  if (cipherText.startsWith('[') || cipherText.startsWith('{')) {
    return cipherText;
  }

  try {
    const parts = cipherText.split(':');
    if (parts.length !== 3) {
      throw new Error('Formato cifrado inválido');
    }
    const [ivHex, authTagHex, encryptedHex] = parts;
    const key = getEncryptionKey();
    const iv = Buffer.from(ivHex, 'hex');
    const authTag = Buffer.from(authTagHex, 'hex');
    const decipher = crypto.createDecipheriv('aes-256-gcm', key, iv);
    decipher.setAuthTag(authTag);

    let decrypted = decipher.update(encryptedHex, 'hex', 'utf8');
    decrypted += decipher.final('utf8');
    return decrypted;
  } catch (err) {
    console.error('Error al descifrar dato biométrico:', err.message);
    throw new Error('Fallo al descifrar dato biométrico');
  }
}
