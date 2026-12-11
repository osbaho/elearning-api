import { useState } from 'react';
import { downloadFromApi } from '../lib/api';

/**
 * Descarga de la constancia del estudiante (PDF) desde el curso y desde el examen: [descargando, descargar].
 * El nombre del archivo lo pone el servidor (`Constancia_CArmMaster_<nombre>.pdf`, DOCUMENTATION.md §9).
 */
export function useCertificateDownload(addToast) {
  const [downloading, setDownloading] = useState(false);

  const download = async () => {
    setDownloading(true);
    try {
      await downloadFromApi('/certificate', 'Constancia_CArmMaster.pdf');
      addToast('Certificado descargado exitosamente', 'success');
    } catch (err) {
      addToast(err.message || 'No se pudo generar el certificado.', 'error');
    } finally {
      setDownloading(false);
    }
  };

  return [downloading, download];
}
