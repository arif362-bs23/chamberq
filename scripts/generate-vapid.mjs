// Prints a new VAPID key pair (P-256) as JSON: { publicKey, privateKey }, both base64url.
import { generateKeyPairSync } from 'node:crypto';

const { publicKey, privateKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' });
const pub = publicKey.export({ format: 'jwk' });
const priv = privateKey.export({ format: 'jwk' });
const raw = Buffer.concat([Buffer.from([4]), Buffer.from(pub.x, 'base64url'), Buffer.from(pub.y, 'base64url')]);
console.log(JSON.stringify({ publicKey: raw.toString('base64url'), privateKey: priv.d }));
