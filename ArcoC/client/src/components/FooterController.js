'use client';

import { useLegalInfo } from '../lib/legal';

/** «Un curso de …» con el responsable configurado en el servidor (GET /api/legal). Sin configurar, nada. */
export default function FooterController() {
  const { info } = useLegalInfo();
  const name = info?.contact?.name;
  if (!name) return null;
  return <p className="footer-controller" id="footer-controller">Un curso de {name}.</p>;
}
