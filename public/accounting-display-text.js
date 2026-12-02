// Presentación de mensajes contables guardados y respuestas de versiones anteriores.
function accountingDisplayText(value) {
  if (typeof value !== 'string') return value;
  return value
    .replace(/\b(?:integración|conexión)\s+Zeus\b(?:®(?:\s+SQL\b)?)?/gi, match => `${match.split(/\s/)[0]} contable`)
    .replace(/\bcuentas?\s+(?:de\s+)?Zeus\b(?:®(?:\s+SQL\b)?)?/gi, match => {
      const account = match.split(/\s/)[0];
      return `${account} ${account.toLowerCase() === 'cuentas' ? 'contables' : 'contable'}`;
    })
    .replace(/\b(de|en|por|con|a|desde)\s+Zeus\b(?:®(?:\s+SQL\b)?)?/gi, (_, preposition) => {
      if (preposition.toLowerCase() === 'de') return `${preposition}l sistema contable`;
      if (preposition.toLowerCase() === 'a') return `${preposition}l sistema contable`;
      return `${preposition} el sistema contable`;
    })
    .replace(/\bZeus\b(?:®(?:\s+SQL\b)?)?/gi, 'Contabilidad');
}
