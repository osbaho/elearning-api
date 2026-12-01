import {
  EXAM_QUESTION_COUNT, EXAM_PASS_SCORE_PERCENT, MAX_EXAM_ATTEMPTS, WILDCARD_COST,
} from './examRules.js';

/**
 * Documentos legales (Fase 7): política de tratamiento de datos personales, términos de uso y los
 * textos de la autorización que el estudiante acepta en el onboarding. Es la única fuente: las
 * páginas /privacidad y /terminos, el onboarding y la renovación los toman de GET /api/legal.
 *
 * SON UN BORRADOR (LEGAL_DRAFT): un abogado debe revisarlos antes del lanzamiento.
 *
 * Publicar una versión nueva:
 *   1. Editar los textos de abajo.
 *   2. Cambiar LEGAL_VERSION y LEGAL_UPDATED_ON. Con la revisión legal hecha, LEGAL_DRAFT = false.
 *   3. Cada estudiante debe aceptar la versión nueva la próxima vez que entre (data_consents
 *      guarda cada aceptación con su versión: es la prueba de la autorización).
 *
 * Los datos del responsable del tratamiento vienen de variables de entorno (LEGAL_*). Si falta
 * alguno, el texto muestra «[pendiente: …]» y la preparación del lanzamiento lo advierte.
 */

export const LEGAL_VERSION = '2026-11-30-borrador';
export const LEGAL_UPDATED_ON = '2026-11-30';
export const LEGAL_DRAFT = true;

/** Datos del responsable del tratamiento (Decreto 1377 de 2013, art. 13) y su variable de entorno. */
export const CONTROLLER_FIELDS = [
  { key: 'name', env: 'LEGAL_ENTITY_NAME', label: 'nombre o razón social del responsable' },
  { key: 'id', env: 'LEGAL_ENTITY_ID', label: 'NIT o documento del responsable' },
  { key: 'address', env: 'LEGAL_ENTITY_ADDRESS', label: 'domicilio y dirección del responsable' },
  { key: 'email', env: 'LEGAL_CONTACT_EMAIL', label: 'correo de contacto' },
  { key: 'phone', env: 'LEGAL_CONTACT_PHONE', label: 'teléfono de contacto' },
];

const LOG_RETENTION_LABEL = 'plazo de conservación de los registros de supervisión (EXAM_LOG_RETENTION_DAYS)';

/** Datos del responsable leídos del entorno; los que faltan quedan en null. */
export function controllerFromEnv(env = process.env) {
  const controller = {};
  for (const field of CONTROLLER_FIELDS) {
    const value = String(env[field.env] ?? '').trim();
    controller[field.key] = value || null;
  }
  if (controller.email && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(controller.email)) controller.email = null;
  return controller;
}

/** Días de conservación de exam_logs, o null si no se definió (0 o vacío = se conservan siempre). */
function logRetentionDays(env) {
  const days = Number.parseInt(env.EXAM_LOG_RETENTION_DAYS, 10);
  return Number.isInteger(days) && days > 0 ? days : null;
}

/** Lo que falta configurar para que los documentos no tengan «[pendiente: …]» del entorno. */
export function missingLegalSettings(env = process.env) {
  const controller = controllerFromEnv(env);
  const missing = CONTROLLER_FIELDS
    .filter((field) => !controller[field.key])
    .map((field) => ({ key: field.key, env: field.env, label: field.label }));
  if (!logRetentionDays(env)) {
    missing.push({ key: 'logRetention', env: 'EXAM_LOG_RETENTION_DAYS', label: LOG_RETENTION_LABEL });
  }
  return missing;
}

const pending = (label) => `[pendiente: ${label}]`;

function formatDay(isoDay) {
  const [y, m, d] = isoDay.split('-').map(Number);
  const months = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto',
    'septiembre', 'octubre', 'noviembre', 'diciembre'];
  return `${d} de ${months[m - 1]} de ${y}`;
}

/** Valores de los marcadores {clave} de los textos. */
function placeholderValues(env) {
  const controller = controllerFromEnv(env);
  const label = (key) => CONTROLLER_FIELDS.find((f) => f.key === key).label;
  const days = logRetentionDays(env);
  return {
    responsable: controller.name || pending(label('name')),
    identificacion: controller.id || pending(label('id')),
    direccion: controller.address || pending(label('address')),
    correo: controller.email || pending(label('email')),
    telefono: controller.phone || pending(label('phone')),
    version: LEGAL_VERSION,
    fecha: formatDay(LEGAL_UPDATED_ON),
    preguntas: String(EXAM_QUESTION_COUNT),
    notaMinima: String(EXAM_PASS_SCORE_PERCENT),
    intentos: String(MAX_EXAM_ATTEMPTS),
    costoComodin: String(WILDCARD_COST),
    retencionRegistros: days ? `durante ${days} días; después se eliminan` : `durante el ${pending(LOG_RETENTION_LABEL)}`,
  };
}

/** Reemplaza los marcadores {clave}. Un marcador desconocido es un error de redacción. */
export function fillPlaceholders(text, values) {
  return text.replace(/\{(\w+)\}/g, (match, key) => {
    if (!(key in values)) throw new Error(`Marcador desconocido en un documento legal: ${match}`);
    return values[key];
  });
}

// ─── Textos ─────────────────────────────────────────────────────────────────
// Cada sección: { id, title, content: [párrafo | { list: [...] }] }

const PRIVACY_POLICY = {
  title: 'Política de tratamiento de datos personales',
  sections: [
    {
      id: 'responsable',
      title: 'Responsable del tratamiento',
      content: [
        '{responsable}, identificado con {identificacion} y con domicilio en {direccion}, es el responsable del tratamiento de los datos personales que se recogen en la plataforma C-Arm Master (en adelante, «la plataforma»).',
        'Correo electrónico: {correo}. Teléfono: {telefono}.',
        'Esta política cumple la Ley 1581 de 2012 y sus normas reglamentarias (Decreto 1377 de 2013, compilado en el Decreto 1074 de 2015).',
      ],
    },
    {
      id: 'alcance',
      title: 'A quién aplica',
      content: [
        'Aplica a las personas que reciben acceso al curso de operación del Arco en C (en adelante, «estudiantes») y a los coordinadores que lo administran. El curso está dirigido a personal de salud mayor de edad; la plataforma no está destinada a menores de 18 años.',
      ],
    },
    {
      id: 'datos',
      title: 'Qué datos tratamos',
      content: [
        {
          list: [
            'Identificación y contacto: nombre, correo electrónico, tipo y número de documento, institución u hospital y promoción.',
            'Datos académicos: avance en el curso, videos vistos y el punto donde quedaste, partidas de los minijuegos (puntaje, errores, dosis simulada y tiempo), Puntos de Reserva, intentos y notas del examen final y el certificado.',
            'Dato biométrico (dato sensible): un vector facial, es decir, 128 números que describen los rasgos de tu rostro. Se calcula en tu navegador a partir de la cámara; no guardamos ni enviamos fotos ni videos.',
            'Registros de supervisión del examen: eventos como ausencia de rostro, más de una persona frente a la cámara, rostro que no coincide con el registrado o salida de la ventana del examen, con la hora en que ocurrieron.',
            'Comunicaciones y soporte: los correos que te envía la plataforma (fecha y estado del envío), los reportes de problemas que abres, las respuestas del coordinador y los avisos dentro de la plataforma.',
            'Datos técnicos: la fecha de tu último ingreso y una cookie de sesión. La dirección IP se usa solo en el momento, para limitar los intentos de acceso abusivos, y no se guarda en la base de datos.',
          ],
        },
      ],
    },
    {
      id: 'finalidades',
      title: 'Para qué los usamos',
      content: [
        {
          list: [
            'Crear y administrar tu cuenta y tu acceso al curso según las fechas de tu promoción.',
            'Impartir el curso: mostrar los contenidos, guardar tu avance y calcular tus puntos.',
            'Verificar tu identidad durante el examen final con el vector facial y supervisar que el examen se presente sin ayudas no permitidas.',
            'Emitir tu certificado y permitir que terceros verifiquen que es auténtico (ver «Verificación de certificados»).',
            'Enviarte los correos del curso: activación de la cuenta, restablecimiento de la contraseña, recordatorios y mensajes de refuerzo que aprueba el coordinador.',
            'Acompañar tu avance: el coordinador del curso ve tu progreso, tus resultados y las alertas de acompañamiento, y puede generar informes de la promoción para tu institución.',
            'Atender tus reportes, consultas y reclamos.',
            'Proteger la plataforma y prevenir fraudes.',
          ],
        },
        'No usamos tus datos con fines publicitarios ni los vendemos.',
      ],
    },
    {
      id: 'biometria',
      title: 'Dato biométrico: autorización especial',
      content: [
        'El vector facial es un dato sensible. Por eso te pedimos una autorización aparte, previa y expresa, antes de registrarlo.',
        'Por tratarse de un dato sensible, no estás obligado(a) a autorizar su tratamiento. Sin esta autorización no es posible presentar el examen supervisado ni obtener el certificado; si no deseas autorizarlo, escríbenos a {correo} para revisar alternativas.',
        'El vector se cifra (AES-256-GCM) antes de guardarlo y solo se usa para compararlo con tu rostro durante el examen; esa comparación se hace en tu navegador. No se comparte con terceros ni se usa para otros fines.',
        'Se conserva mientras tengas una cuenta activa en el curso y se elimina cuando revoques la autorización o pidas suprimirlo. [pendiente: definir si se elimina automáticamente al terminar el curso o al cierre de la promoción].',
      ],
    },
    {
      id: 'certificados',
      title: 'Verificación de certificados',
      content: [
        'Cuando apruebas el examen recibes un certificado con un código y un QR. Cualquier persona que tenga ese código puede comprobar en la plataforma que el certificado es auténtico. La verificación muestra tu nombre, tu institución, la fecha de emisión, tu nota y los últimos dígitos de tu documento (por ejemplo, ••• 1234).',
      ],
    },
    {
      id: 'terceros',
      title: 'Con quién compartimos los datos',
      content: [
        {
          list: [
            'Con la institución que contrata el curso, por medio de su coordinador: avance, resultados, alertas e informes de la promoción.',
            'Con los proveedores que necesitamos para operar la plataforma, que actúan como encargados del tratamiento bajo contrato: hospedaje del servidor y de la base de datos [pendiente: proveedor y país] y envío de correos [pendiente: proveedor y país].',
            'Con las autoridades, cuando una norma o una orden judicial lo exija.',
          ],
        },
        'Si alguno de estos proveedores guarda los datos fuera de Colombia, la transferencia se hará a países con un nivel adecuado de protección según la Superintendencia de Industria y Comercio, o con tu autorización expresa.',
      ],
    },
    {
      id: 'seguridad',
      title: 'Cómo protegemos los datos',
      content: [
        {
          list: [
            'Conexión cifrada (HTTPS).',
            'Contraseñas guardadas con un algoritmo de un solo sentido (bcrypt): nadie puede leerlas.',
            'Vector facial cifrado con AES-256-GCM.',
            'Acceso por roles: solo los coordinadores del curso ven la información de los estudiantes, y sus acciones quedan registradas.',
            'Copias de seguridad cifradas [pendiente: confirmar con el proveedor de hospedaje].',
          ],
        },
      ],
    },
    {
      id: 'conservacion',
      title: 'Cuánto tiempo los conservamos',
      content: [
        'Los datos de la cuenta y del curso se conservan mientras dure el curso y el tiempo necesario para responder por el certificado emitido [pendiente: plazo definido por el responsable].',
        'Los registros de supervisión del examen se conservan {retencionRegistros}.',
        'El vector facial se conserva como se indica en «Dato biométrico: autorización especial».',
      ],
    },
    {
      id: 'derechos',
      title: 'Tus derechos',
      content: [
        'Como titular de los datos tienes derecho a:',
        {
          list: [
            'Conocer, actualizar y rectificar tus datos.',
            'Pedir prueba de la autorización que nos diste.',
            'Saber, si lo pides, qué uso le hemos dado a tus datos.',
            'Presentar quejas ante la Superintendencia de Industria y Comercio por infracciones a la ley, una vez agotado el trámite de consulta o reclamo ante nosotros.',
            'Revocar la autorización o pedir que se eliminen tus datos. No procede cuando exista un deber legal o contractual de conservarlos, por ejemplo, el registro de un certificado ya emitido.',
            'Acceder gratis a tus datos personales.',
          ],
        },
        'En «Mi progreso» puedes consultar en cualquier momento los datos de tu cuenta y tu avance.',
      ],
    },
    {
      id: 'procedimiento',
      title: 'Cómo ejercer tus derechos',
      content: [
        'Escribe a {correo} con tu nombre, tu documento, lo que solicitas y un medio para responderte. Si actúas en nombre de otra persona, adjunta el documento que te autoriza.',
        'Consultas: respondemos en máximo 10 días hábiles. Si no es posible, te avisamos el motivo y respondemos dentro de los 5 días hábiles siguientes.',
        'Reclamos (corregir, actualizar o eliminar datos, o revocar la autorización): respondemos en máximo 15 días hábiles. Si no es posible, te avisamos el motivo y respondemos dentro de los 8 días hábiles siguientes. Si el reclamo está incompleto, dentro de los 5 días siguientes te pediremos completarlo; si pasan 2 meses sin que lo hagas, se entenderá que desististe.',
      ],
    },
    {
      id: 'cookies',
      title: 'Cookies y almacenamiento del navegador',
      content: [
        'Usamos una cookie de sesión, necesaria para mantenerte conectado(a); dura hasta 12 horas o hasta que cierres sesión. Durante el examen, el navegador guarda temporalmente tus respuestas para no perderlas si recargas la página, y recuerda si ya viste el recorrido guiado del curso. No usamos cookies de publicidad ni de analítica de terceros.',
      ],
    },
    {
      id: 'vigencia',
      title: 'Vigencia y cambios',
      content: [
        'Esta política rige desde el {fecha} (versión {version}). Si la cambiamos, te pediremos aceptar la versión nueva la próxima vez que entres a la plataforma.',
        'Las bases de datos estarán vigentes mientras sean necesarias para cumplir las finalidades descritas [pendiente: período de vigencia de la base de datos].',
      ],
    },
  ],
};

const TERMS_OF_USE = {
  title: 'Términos de uso',
  sections: [
    {
      id: 'objeto',
      title: 'Qué es la plataforma',
      content: [
        'C-Arm Master es una plataforma de formación en línea sobre la operación segura del Arco en C y la protección radiológica, con videos, minijuegos de simulación y un examen final supervisado. La presta {responsable} (en adelante, «nosotros»).',
        'Al aceptar estos términos en tu registro, te comprometes a usar la plataforma como aquí se describe.',
      ],
    },
    {
      id: 'cuenta',
      title: 'Tu cuenta',
      content: [
        {
          list: [
            'La cuenta la crea el coordinador de tu institución. La activas con un enlace personal que vence y solo sirve una vez.',
            'Es personal e intransferible: no compartas tu contraseña ni permitas que otra persona haga el curso o el examen por ti.',
            'Mantén tus datos al día; si ves un error, avísanos.',
            'Tienes acceso entre las fechas de inicio y cierre de tu promoción. Después del cierre puedes consultar tu avance, pero no registrar actividad nueva.',
          ],
        },
      ],
    },
    {
      id: 'curso',
      title: 'Cómo funciona el curso',
      content: [
        {
          list: [
            'El curso tiene 5 módulos; cada uno combina videos y minijuegos que se completan en orden.',
            'Los videos no se pueden adelantar más allá de lo que ya viste.',
            'Los minijuegos otorgan Puntos de Reserva según tu desempeño. Un minijuego finalizado se puede seguir practicando, sin sumar puntos.',
            'El examen final tiene {preguntas} preguntas tomadas de un banco más amplio. Necesitas {notaMinima}% para aprobar y tienes hasta {intentos} intentos; el coordinador puede conceder intentos adicionales después de revisar un caso.',
            'Durante el examen puedes usar el comodín 50/50, que cuesta {costoComodin} Puntos de Reserva.',
          ],
        },
      ],
    },
    {
      id: 'supervision',
      title: 'Supervisión del examen',
      content: [
        'El examen se presenta con la cámara encendida. La plataforma compara tu rostro con el vector facial registrado y detecta la ausencia de rostro, la presencia de otra persona y la salida de la ventana del examen. Para esto necesitas autorizar el tratamiento de tu dato biométrico (ver la Política de tratamiento de datos personales).',
        'Una ausencia de rostro o una diferencia de identidad confirmada durante 30 segundos seguidos suspende el intento. Si crees que fue un error (por ejemplo, una falla de la cámara o de la conexión), repórtalo desde la plataforma: el coordinador revisa el caso y puede conceder un intento adicional.',
      ],
    },
    {
      id: 'conducta',
      title: 'Uso aceptable',
      content: [
        {
          list: [
            'No suplantes a otra persona ni dejes que alguien presente el examen por ti.',
            'No copies, grabes ni difundas las preguntas del examen ni el contenido del curso.',
            'No intentes alterar el funcionamiento de la plataforma o del simulador, ni acceder a información de otros usuarios.',
            'Usa los reportes de problemas para lo que te pase en el curso; el coordinador te responde por la plataforma.',
          ],
        },
        'Si incumples estas reglas, el coordinador puede suspender tu cuenta, anular partidas o intentos y dejar sin efecto el certificado obtenido de forma irregular.',
      ],
    },
    {
      id: 'certificado',
      title: 'Certificado',
      content: [
        'Al aprobar el examen recibes un certificado con un código de verificación y un QR. Certifica que completaste esta formación en línea; no reemplaza la formación práctica supervisada, la habilitación profesional ni los requisitos de tu institución o de la normativa de protección radiológica.',
        'Cualquier persona con el código puede comprobar que es auténtico (ver la Política de tratamiento de datos personales).',
      ],
    },
    {
      id: 'propiedad',
      title: 'Propiedad intelectual',
      content: [
        'Los videos, textos, preguntas, simulaciones, marcas y demás contenidos pertenecen a {responsable} o a sus licenciantes. Te damos una licencia personal, no exclusiva e intransferible para usarlos durante el curso con fines de formación. No está permitido copiarlos, distribuirlos ni usarlos con fines comerciales sin autorización escrita.',
      ],
    },
    {
      id: 'alcance-educativo',
      title: 'Alcance educativo',
      content: [
        'La plataforma es una herramienta de formación. Los simuladores son aproximaciones con fines didácticos: no reproducen con exactitud un equipo real ni sustituyen los manuales del fabricante, los protocolos de tu institución ni las indicaciones del responsable de protección radiológica.',
      ],
    },
    {
      id: 'disponibilidad',
      title: 'Disponibilidad y soporte',
      content: [
        'Procuramos que la plataforma esté disponible de forma continua, pero puede haber interrupciones por mantenimiento o fallas. Si algo no funciona, repórtalo desde la plataforma o escribe a {correo}.',
        'Tu avance se guarda en el servidor. Si una falla técnica afecta una partida o un intento del examen, el coordinador puede revisar el caso, reabrir el paso o conceder un intento adicional.',
      ],
    },
    {
      id: 'responsabilidad',
      title: 'Responsabilidad',
      content: [
        'En la medida en que la ley lo permita, no respondemos por fallas de tu equipo, de tu conexión a internet o de tu cámara, ni por el uso que hagas de lo aprendido fuera de la plataforma. Nada de esto limita los derechos que te reconoce la ley.',
      ],
    },
    {
      id: 'datos-personales',
      title: 'Datos personales',
      content: [
        'El tratamiento de tus datos se rige por la Política de tratamiento de datos personales, que forma parte de estos términos.',
      ],
    },
    {
      id: 'cierre',
      title: 'Suspensión y cierre de la cuenta',
      content: [
        'El coordinador puede desactivar tu cuenta cuando termine tu vinculación con el curso o si incumples estos términos. Puedes pedir el cierre de tu cuenta escribiendo a {correo}.',
      ],
    },
    {
      id: 'cambios',
      title: 'Cambios a estos términos',
      content: [
        'Si cambiamos estos términos, publicaremos la versión nueva y te pediremos aceptarla la próxima vez que entres. Versión vigente: {version}, del {fecha}.',
      ],
    },
    {
      id: 'ley',
      title: 'Ley aplicable',
      content: [
        'Estos términos se rigen por las leyes de la República de Colombia. Las controversias se resolverán ante los jueces competentes de Colombia.',
      ],
    },
    {
      id: 'contacto',
      title: 'Contacto',
      content: [
        '{responsable} · {direccion} · {correo} · {telefono}',
      ],
    },
  ],
};

/** Textos de la autorización que el estudiante acepta (onboarding y renovación). */
const CONSENT_TEXTS = {
  terms: 'He leído y acepto los Términos de uso y la Política de tratamiento de datos personales.',
  biometric: 'Autorizo de forma previa, expresa e informada el tratamiento de mi dato biométrico (vector facial) para verificar mi identidad durante el examen del curso.',
  biometricNote: 'Es un dato sensible: no estás obligado(a) a autorizarlo. El vector se calcula en tu navegador y se guarda cifrado; no se guardan fotos ni videos.',
  videoCall: 'No autorizo el tratamiento de mi dato biométrico. Presentaré el examen por videollamada, supervisado por un auditor.',
  videoCallNote: 'La videollamada se programa dentro de los 30 días siguientes a tu registro y está sujeta a la disponibilidad de quien presta el curso. El resto del curso lo haces igual, en línea.',
};

function fillDocument(doc, values) {
  return {
    title: doc.title,
    sections: doc.sections.map((section) => ({
      id: section.id,
      title: section.title,
      content: section.content.map((block) => (typeof block === 'string'
        ? fillPlaceholders(block, values)
        : { list: block.list.map((item) => fillPlaceholders(item, values)) })),
    })),
  };
}

/** Lo que publica GET /api/legal: versión, documentos con los datos del entorno y textos de la autorización. */
export function legalInfo(env = process.env) {
  const values = placeholderValues(env);
  return {
    version: LEGAL_VERSION,
    updatedOn: LEGAL_UPDATED_ON,
    draft: LEGAL_DRAFT,
    contact: { email: controllerFromEnv(env).email },
    consent: { ...CONSENT_TEXTS },
    documents: {
      privacy: fillDocument(PRIVACY_POLICY, values),
      terms: fillDocument(TERMS_OF_USE, values),
    },
  };
}
