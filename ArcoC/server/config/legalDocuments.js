import crypto from 'crypto';
import {
  EXAM_QUESTION_COUNT, EXAM_PASS_SCORE_PERCENT, MAX_EXAM_ATTEMPTS, WILDCARD_COST, EXAM_TIME_LIMIT_MINUTES,
  PROCTORING_MAX_GAP_SECONDS,
} from './examRules.js';
import { COURSE_HOURS } from './curriculum.js';
import { RETENTION } from './retention.js';
import { VIDEO_CALL_DEADLINE_BUSINESS_DAYS } from '../services/videoCallExam.js';

/**
 * Documentos legales (Fase 7): política de tratamiento de datos personales, términos de uso y los
 * textos de la autorización que el estudiante acepta en el onboarding. Es la única fuente: las
 * páginas /privacidad y /terminos, el onboarding y la renovación los toman de GET /api/legal.
 *
 * Versión 2026-12-01: corrige los hallazgos de la revisión legal L-01 a L-17 (modalidad sin dato
 * biométrico, comparación de identidad en el servidor, constancia, plazos de conservación,
 * procedimiento ante suspensiones y sanciones, incidentes de seguridad, accesibilidad, relación
 * B2B, Resolución 1811 de 2025). SIGUE SIENDO UN BORRADOR (LEGAL_DRAFT): un abogado debe revisarlo
 * antes del lanzamiento.
 *
 * Publicar una versión nueva:
 *   1. Editar los textos de abajo.
 *   2. Cambiar LEGAL_VERSION y LEGAL_UPDATED_ON. Con la revisión legal hecha, LEGAL_DRAFT = false.
 *   3. Cada estudiante debe aceptar la versión nueva la próxima vez que entre (data_consents
 *      guarda cada aceptación con su versión, y legal_document_versions el texto de cada versión:
 *      es la prueba de lo que autorizó).
 *
 * Los datos del responsable del tratamiento vienen de variables de entorno (LEGAL_*). Si falta
 * alguno, el texto muestra «[pendiente: …]» y la preparación del lanzamiento lo advierte.
 */

export const LEGAL_VERSION = '2026-12-15-borrador';
export const LEGAL_UPDATED_ON = '2026-12-15';
export const LEGAL_DRAFT = true;

/** Datos del responsable del tratamiento (Decreto 1377 de 2013, art. 13) y su variable de entorno. */
export const CONTROLLER_FIELDS = [
  { key: 'name', env: 'LEGAL_ENTITY_NAME', label: 'nombre o razón social del responsable' },
  { key: 'id', env: 'LEGAL_ENTITY_ID', label: 'NIT o documento del responsable' },
  { key: 'address', env: 'LEGAL_ENTITY_ADDRESS', label: 'domicilio y dirección del responsable' },
  { key: 'email', env: 'LEGAL_CONTACT_EMAIL', label: 'correo de contacto' },
  { key: 'phone', env: 'LEGAL_CONTACT_PHONE', label: 'teléfono de contacto' },
];

/**
 * Encargados que operan la plataforma (Decreto 1377 de 2013, arts. 24 y 25): se conocen el día del
 * montaje, al contratar el servidor, el correo y la videollamada. Cada variable lleva el proveedor y
 * el país donde trata los datos, p. ej. «DigitalOcean (Estados Unidos)».
 */
export const PROVIDER_FIELDS = [
  { key: 'proveedorHospedaje', env: 'LEGAL_HOSTING_PROVIDER', label: 'proveedor y país del hospedaje' },
  { key: 'proveedorCorreo', env: 'LEGAL_EMAIL_PROVIDER', label: 'proveedor y país del correo' },
  { key: 'proveedorVideollamada', env: 'LEGAL_VIDEOCALL_PROVIDER', label: 'proveedor y país de la videollamada' },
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

function backupDays(env) {
  const days = Number.parseInt(env.BACKUP_KEEP_DAYS, 10);
  return Number.isInteger(days) && days > 0 ? days : RETENTION.defaultBackupDays;
}

/** Lo que falta configurar para que los documentos no tengan «[pendiente: …]» del entorno. */
export function missingLegalSettings(env = process.env) {
  const controller = controllerFromEnv(env);
  const missing = CONTROLLER_FIELDS
    .filter((field) => !controller[field.key])
    .map((field) => ({ key: field.key, env: field.env, label: field.label }));
  for (const field of PROVIDER_FIELDS) {
    if (!String(env[field.env] ?? '').trim()) missing.push({ key: field.key, env: field.env, label: field.label });
  }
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
    minutosExamen: String(EXAM_TIME_LIMIT_MINUTES),
    segundosSinCamara: String(PROCTORING_MAX_GAP_SECONDS),
    horasTotales: String(COURSE_HOURS.total),
    horasVirtuales: String(COURSE_HOURS.virtual),
    horasPractica: String(COURSE_HOURS.practical),
    diasBiometrico: String(RETENTION.biometricDaysAfterExam),
    aniosCurso: String(RETENTION.courseDataYearsAfterCohort),
    aniosConstancia: String(RETENTION.certificateRecordYears),
    diasRegistrosTecnicos: String(RETENTION.technicalLogDays),
    diasRespaldos: String(backupDays(env)),
    aniosPersonal: String(RETENTION.staffYearsAfterDeactivation),
    diasVideollamada: String(VIDEO_CALL_DEADLINE_BUSINESS_DAYS),
    retencionRegistros: days ? `durante ${days} días; después se eliminan` : `durante el ${pending(LOG_RETENTION_LABEL)}`,
    ...Object.fromEntries(PROVIDER_FIELDS.map((field) => [field.key, String(env[field.env] ?? '').trim() || pending(field.label)])),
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
        'Correo electrónico: {correo}. Teléfono: {telefono}. Este correo es también el canal del área responsable de atender tus consultas, reclamos y solicitudes sobre tus datos.',
        'Esta política se rige por la Ley 1581 de 2012 y sus normas reglamentarias (Decreto 1377 de 2013, compilado en el Decreto 1074 de 2015).',
      ],
    },
    {
      id: 'alcance',
      title: 'A quién aplica',
      content: [
        'Aplica a las personas que reciben acceso al curso de operación del Arco en C (en adelante, «estudiantes») y al personal que lo administra. El curso lo contratan instituciones (hospitales, clínicas, universidades u otras organizaciones) para su personal; hoy no se vende a personas naturales.',
        'En esta política, «administradores» son las personas de {responsable} que gestionan el curso, y «coordinadores» son las personas que designa tu institución para acompañar a sus estudiantes: un coordinador solo ve a los estudiantes de las promociones que tiene asignadas.',
        'El curso está dirigido a personal de salud mayor de edad. La plataforma no está destinada a menores de 18 años: al registrarte declaras ser mayor de edad.',
      ],
    },
    {
      id: 'datos',
      title: 'Qué datos tratamos',
      content: [
        {
          list: [
            'Identificación y contacto: nombre, correo electrónico, tipo y número de documento, institución u hospital y promoción.',
            'Datos académicos: avance en el curso, videos vistos y el punto donde quedaste, partidas de los minijuegos (puntaje, errores, dosis simulada y tiempo), Puntos de Reserva, intentos y notas del examen final, el resultado de la práctica presencial en el simulador de realidad virtual y la constancia.',
            'Dato biométrico (dato sensible), solo si lo autorizas: un vector facial, es decir, 128 números que describen los rasgos de tu rostro. Se calcula en tu navegador a partir de la cámara; no guardamos ni enviamos fotos ni videos.',
            'Registros de supervisión del examen: eventos como ausencia de rostro, más de una persona frente a la cámara, rostro que no coincide con el registrado o salida de la ventana del examen, con la hora en que ocurrieron. Si presentas el examen por videollamada, la fecha de la llamada y el nombre del auditor.',
            'Comunicaciones y soporte: los correos que te envía la plataforma (fecha y estado del envío), los reportes de problemas que abres, las respuestas que recibes y los avisos dentro de la plataforma. Te pedimos no incluir en los reportes datos de salud u otros datos sensibles: no hacen falta para atenderlos.',
            'Datos técnicos: la fecha de tu último ingreso, una cookie de sesión y la dirección IP desde la que te conectas.',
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
            'Verificar tu identidad durante el examen final, con el vector facial si lo autorizaste o con un auditor por videollamada si no, y supervisar que el examen se presente sin ayudas no permitidas.',
            'Registrar la práctica presencial en el simulador de realidad virtual, emitir tu constancia y permitir que terceros verifiquen que es auténtica (ver «Verificación de constancias»).',
            'Enviarte los correos del curso: activación de la cuenta, restablecimiento de la contraseña, recordatorios y mensajes de refuerzo que aprueba un administrador o tu coordinador.',
            'Acompañar tu avance: los administradores y tu coordinador ven tu progreso, tus resultados y las alertas de acompañamiento, y generan informes de la promoción para tu institución.',
            'Atender tus reportes, consultas y reclamos.',
            'Proteger la plataforma, prevenir fraudes y limitar los intentos de acceso abusivos.',
          ],
        },
        'No usamos tus datos con fines publicitarios ni los vendemos.',
      ],
    },
    {
      id: 'biometria',
      title: 'Dato biométrico: es opcional',
      content: [
        'El vector facial es un dato sensible. No estás obligado(a) a autorizar su tratamiento, y ninguna parte del curso depende de que lo hagas: al registrarte eliges cómo presentar el examen final.',
        {
          list: [
            'Con verificación facial: autorizas, de forma previa, expresa e informada, el tratamiento del vector facial y registras tu rostro. Durante el examen, tu navegador calcula el vector del cuadro de la cámara y lo envía cifrado (HTTPS) al servidor, que lo compara con el registrado y lo descarta: el vector de cada momento no se guarda.',
            'Por videollamada, sin dato biométrico: un auditor supervisa tu examen en una videollamada. Elige esta opción al registrarte o escribe a {correo}; un administrador la programa en un plazo máximo de {diasVideollamada} días hábiles desde tu solicitud. Si no puedes asistir en esa fecha, quedas para la siguiente que se programe. No se registra ni se guarda tu vector facial.',
          ],
        },
        'El vector se cifra (AES-256-GCM) antes de guardarlo y solo se usa para verificar tu identidad en el examen. No se comparte con terceros ni con tu institución, ni se usa para otros fines.',
        'Se elimina automáticamente {diasBiometrico} días después de que apruebes el examen o de que se cierre tu promoción, lo que ocurra primero, o antes si revocas la autorización o pides suprimirlo.',
        'Puedes retirar esta autorización cuando quieras, sin costo, desde «Mi progreso» en la plataforma o escribiendo a {correo}. El vector se borra de inmediato y presentas el examen por videollamada.',
        'Si tu institución es tu empleador, no puede exigirte el dato biométrico: la videollamada es siempre una opción.',
      ],
    },
    {
      id: 'camara',
      title: 'La cámara durante el examen',
      content: [
        'Con verificación facial, la cámara detecta si hay un rostro, si hay más de una persona y si el rostro coincide con el registrado. Si otra persona aparece en la imagen, solo se registra que hubo más de un rostro y la hora; no se guarda su imagen ni ningún dato que la identifique.',
      ],
    },
    {
      id: 'certificados',
      title: 'Verificación de constancias',
      content: [
        'Cuando apruebas el examen y la práctica presencial recibes una constancia con un código y un QR. Cualquier persona que tenga ese código puede comprobar en la plataforma que la constancia es auténtica. La verificación muestra tu nombre, tu institución, el curso, la fecha de emisión y los últimos dígitos de tu documento (por ejemplo, ••• 1234); no muestra tu nota.',
      ],
    },
    {
      id: 'terceros',
      title: 'Con quién compartimos los datos',
      content: [
        {
          list: [
            'Con la institución que contrata el curso, por medio de sus coordinadores y de los informes que le enviamos: avance, resultados, la práctica presencial, alertas e informes de la promoción. La institución trata lo que recibe como responsable, según su propia política de datos, y solo para gestionar la formación de su personal. Nunca recibe tu vector facial.',
            'Con los proveedores que necesitamos para operar la plataforma, que actúan como encargados del tratamiento por nuestra cuenta y bajo un contrato de transmisión de datos: hospedaje del servidor y de la base de datos ({proveedorHospedaje}), envío de correos ({proveedorCorreo}) y, si presentas el examen por videollamada, la plataforma de videollamada ({proveedorVideollamada}).',
            'Con las autoridades, cuando una norma o una orden judicial lo exija.',
          ],
        },
        'Si alguno de estos proveedores trata los datos fuera de Colombia, se trata de una transmisión internacional a un encargado, amparada por el contrato de transmisión (Decreto 1377 de 2013, arts. 24 y 25). No transferimos tus datos a otros responsables fuera de Colombia.',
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
            'Vector facial cifrado con AES-256-GCM; el vector registrado nunca se envía a tu navegador.',
            'Acceso por roles: solo los administradores y los coordinadores (cada uno con sus promociones) ven la información de los estudiantes, y sus acciones quedan registradas.',
            'Copias de seguridad cifradas, que se conservan {diasRespaldos} días.',
          ],
        },
        'Si ocurre un incidente de seguridad que afecte tus datos, lo informaremos a la Superintendencia de Industria y Comercio dentro de los 15 días hábiles siguientes a conocerlo y te avisaremos por correo con lo ocurrido y lo que puedes hacer.',
      ],
    },
    {
      id: 'conservacion',
      title: 'Cuánto tiempo los conservamos',
      content: [
        {
          list: [
            'Vector facial: hasta {diasBiometrico} días después de que apruebes el examen o se cierre tu promoción (ver «Dato biométrico: es opcional»).',
            'Datos de la cuenta y del curso (avance, partidas, intentos y la práctica): hasta {aniosCurso} años después del cierre de tu promoción, para atender reclamos y auditorías de tu institución. Después se anonimizan.',
            'Registro de tu constancia (nombre, documento, curso, fecha y código): {aniosConstancia} años desde su emisión, para que se pueda verificar y para responder por ella.',
            'Registros de supervisión del examen: {retencionRegistros}.',
            'Registros técnicos con tu dirección IP: {diasRegistrosTecnicos} días.',
            'Copias de seguridad: {diasRespaldos} días. Un dato que se elimina deja de estar en las copias cuando estas vencen.',
            'Cuentas de administradores y coordinadores: mientras estén activas y hasta {aniosPersonal} años después de desactivadas. Después se anonimizan el nombre y el correo.',
          ],
        },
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
            'Revocar la autorización o pedir que se eliminen tus datos. No procede cuando exista un deber legal o contractual de conservarlos, por ejemplo, el registro de una constancia ya emitida. La autorización biométrica la puedes retirar tú mismo(a) desde «Mi progreso».',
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
      id: 'accesibilidad',
      title: 'Accesibilidad',
      content: [
        'Si tienes una discapacidad o una condición que te dificulte usar la cámara, los videos o los minijuegos, escríbenos a {correo}: buscaremos un ajuste razonable, como presentar el examen por videollamada o recibir los contenidos en otro formato.',
      ],
    },
    {
      id: 'personal',
      title: 'Personal que administra el curso',
      content: [
        'De los administradores y coordinadores tratamos su nombre, su correo, las promociones asignadas, la fecha de su último ingreso y la bitácora de las acciones que hacen en el panel. Los usamos para darles acceso solo a lo que les corresponde y para poder demostrar quién hizo cada cambio. Quien ve datos de los estudiantes debe guardar reserva sobre ellos y usarlos solo para la formación.',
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
        'Esta política rige desde el {fecha} (versión {version}). Si la cambiamos, te pediremos aceptar la versión nueva la próxima vez que entres a la plataforma, y conservamos el texto de cada versión que aceptaste.',
        'Las bases de datos estarán vigentes mientras sean necesarias para cumplir las finalidades descritas, con los plazos de «Cuánto tiempo los conservamos».',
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
        'C-Arm Master es un curso de formación en el manejo y la operación del Arco en C, con videos, lecturas, minijuegos de simulación, un examen final supervisado y una práctica presencial en un simulador de realidad virtual. Lo presta {responsable} (en adelante, «nosotros»).',
        'Es un curso de educación informal (Decreto 1075 de 2015, art. 2.6.6.8): la constancia que recibes al aprobarlo no conduce a título ni a certificado de aptitud ocupacional.',
        'El curso lo contrata tu institución. Tu acceso depende de ese contrato y de las fechas de tu promoción; nosotros no te cobramos por él.',
        'Al aceptar estos términos en tu registro, declaras ser mayor de edad y te comprometes a usar la plataforma como aquí se describe.',
      ],
    },
    {
      id: 'cuenta',
      title: 'Tu cuenta',
      content: [
        {
          list: [
            'La cuenta la crea un administrador o el coordinador de tu institución. La activas con un enlace personal que vence y solo sirve una vez.',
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
            'El curso tiene una intensidad de {horasTotales} horas: unas {horasVirtuales} horas en línea (5 módulos de videos, lecturas y minijuegos que se completan en orden, y el examen final) y {horasPractica} horas de práctica presencial en un simulador de realidad virtual, con un auditor.',
            'Los videos no se pueden adelantar más allá de lo que ya viste.',
            'Los minijuegos otorgan Puntos de Reserva según tu desempeño. Un minijuego finalizado se puede seguir practicando, sin sumar puntos.',
            'El examen final tiene {preguntas} preguntas tomadas de un banco más amplio y un máximo de {minutosExamen} minutos por intento. Necesitas {notaMinima}% para aprobar y tienes hasta {intentos} intentos; un administrador o tu coordinador puede conceder intentos adicionales después de revisar un caso.',
            'Durante el examen puedes usar el comodín 50/50, que cuesta {costoComodin} Puntos de Reserva.',
            'La práctica presencial la programa tu institución con nosotros; un administrador o tu coordinador registra su resultado en la plataforma.',
          ],
        },
      ],
    },
    {
      id: 'supervision',
      title: 'Supervisión del examen',
      content: [
        'Al registrarte eliges cómo presentar el examen:',
        {
          list: [
            'Con verificación facial: con la cámara encendida, la plataforma compara tu rostro con el vector facial registrado y detecta la ausencia de rostro, la presencia de otra persona y la salida de la ventana del examen.',
            'Por videollamada: un auditor supervisa el examen en una videollamada. Elige esta opción al registrarte o escribe a {correo}; un administrador la programa en un plazo máximo de {diasVideollamada} días hábiles desde tu solicitud. Si no puedes asistir en esa fecha, quedas para la siguiente que se programe. El examen se abre durante la llamada.',
          ],
        },
        'Con verificación facial, una ausencia de rostro o una diferencia de identidad durante 30 segundos seguidos, o una pérdida de la señal de la cámara de más de 30 segundos, suspende el intento. Un intento con una interrupción de la supervisión de más de {segundosSinCamara} segundos no se puede calificar. El reconocimiento facial puede equivocarse (por la luz, la cámara o la conexión): por eso ninguna suspensión es definitiva sin la revisión de una persona.',
        'Si tu intento se suspende o no se puede calificar, puedes reportarlo desde la plataforma. Un administrador o tu coordinador revisa el caso en un plazo de 5 días hábiles y, si fue una falla técnica o un error del reconocimiento, te concede un intento adicional. Te informamos el resultado de la revisión.',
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
            'Usa los reportes de problemas para lo que te pase en el curso; te respondemos por la plataforma.',
          ],
        },
      ],
    },
    {
      id: 'sanciones',
      title: 'Incumplimientos y debido proceso',
      content: [
        'Si encontramos indicios de que incumpliste estas reglas (por ejemplo, una suplantación), antes de decidir:',
        {
          list: [
            'te informamos por escrito qué encontramos y en qué te afecta;',
            'tienes 5 días hábiles para dar tu versión y aportar pruebas;',
            'decidimos de forma motivada y te comunicamos la decisión;',
            'puedes pedir que la reconsideremos dentro de los 5 días hábiles siguientes.',
          ],
        },
        'Según la gravedad, la decisión puede ser anular la partida o el intento, suspender tu cuenta o dejar sin efecto la constancia obtenida de forma irregular. Mientras se decide, podemos suspender de forma preventiva la verificación pública de la constancia.',
      ],
    },
    {
      id: 'certificado',
      title: 'Constancia',
      content: [
        'Al aprobar el examen y la práctica presencial recibes una constancia de aprobación del curso, con su intensidad horaria, un código de verificación y un QR.',
        'Es una constancia de formación en el manejo y la operación del Arco en C. No es un título, no es un curso de protección radiológica y no reemplaza la formación, la habilitación ni las licencias que exigen la Resolución 1811 de 2025 del Ministerio de Salud y Protección Social, las demás normas de protección radiológica ni tu institución. La protección radiológica se trata porque es necesaria para usar el equipo de forma segura y evitar daños prevenibles al personal y a los pacientes.',
        'Cualquier persona con el código puede comprobar que es auténtica (ver la Política de tratamiento de datos personales).',
      ],
    },
    {
      id: 'propiedad',
      title: 'Propiedad intelectual',
      content: [
        'Los videos, textos, imágenes, preguntas, simulaciones, marcas y demás contenidos pertenecen a {responsable} o a sus licenciantes. Parte de los videos y de las imágenes se crearon con herramientas de inteligencia artificial bajo licencia. Te damos una licencia personal, no exclusiva e intransferible para usarlos durante el curso con fines de formación. No está permitido copiarlos, distribuirlos ni usarlos con fines comerciales sin autorización escrita.',
        'Las marcas de los fabricantes de equipos que se mencionan pertenecen a sus titulares y se citan solo como referencia.',
      ],
    },
    {
      id: 'alcance-educativo',
      title: 'Alcance educativo',
      content: [
        'La plataforma es una herramienta de formación. Los simuladores son aproximaciones con fines didácticos: no reproducen con exactitud un equipo real ni sustituyen los manuales del fabricante, los protocolos de tu institución ni las indicaciones del oficial de protección radiológica.',
        'Las referencias normativas siguen la Resolución 1811 de 2025 del Ministerio de Salud y Protección Social. Las guías de otros países que se citan (por ejemplo, las de la Asociación Chilena de Seguridad) son material de referencia, no normas obligatorias en Colombia.',
      ],
    },
    {
      id: 'disponibilidad',
      title: 'Disponibilidad y soporte',
      content: [
        'Procuramos que la plataforma esté disponible de forma continua, pero puede haber interrupciones por mantenimiento o fallas. Si algo no funciona, repórtalo desde la plataforma o escribe a {correo}.',
        'Tu avance se guarda en el servidor. Si una falla técnica afecta una partida o un intento del examen, un administrador o tu coordinador puede revisar el caso, reabrir el paso o conceder un intento adicional.',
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
        'Un administrador o tu coordinador puede desactivar tu cuenta cuando termine tu vinculación con el curso o, con el procedimiento de «Incumplimientos y debido proceso», si incumples estos términos. Puedes pedir el cierre de tu cuenta escribiendo a {correo}.',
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
        '{responsable} · {identificacion} · {direccion} · {correo} · {telefono}',
      ],
    },
  ],
};

/** Textos de la autorización que el estudiante acepta (onboarding y renovación). */
const CONSENT_TEXTS = {
  terms: 'Declaro ser mayor de edad y he leído y acepto los Términos de uso y la Política de tratamiento de datos personales.',
  biometric: 'Autorizo de forma previa, expresa e informada el tratamiento de mi dato biométrico (vector facial) para verificar mi identidad durante el examen del curso.',
  biometricNote: 'Es un dato sensible: no estás obligado(a) a autorizarlo. El vector se calcula en tu navegador, se compara en el servidor y se guarda cifrado; no se guardan fotos ni videos. Se elimina al terminar tu examen o tu promoción, y puedes retirar la autorización cuando quieras desde «Mi progreso».',
  videoCall: 'No autorizo el tratamiento de mi dato biométrico. Presentaré el examen por videollamada, supervisado por un auditor.',
  videoCallNote: `Un administrador la programa en un plazo máximo de ${VIDEO_CALL_DEADLINE_BUSINESS_DAYS} días hábiles. Si no puedes asistir en esa fecha, quedas para la siguiente que se programe. El resto del curso lo haces igual, en línea.`,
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
    // Nombre del responsable: lo muestra el pie de página
    contact: { email: controllerFromEnv(env).email, name: controllerFromEnv(env).name },
    consent: { ...CONSENT_TEXTS },
    documents: {
      privacy: fillDocument(PRIVACY_POLICY, values),
      terms: fillDocument(TERMS_OF_USE, values),
    },
  };
}

/**
 * Texto completo de la versión vigente, tal como lo ve el estudiante, y su SHA-256. Se archiva en
 * legal_document_versions al arrancar: es la prueba de lo que aceptó cada estudiante (L-13).
 */
export function legalArchiveEntry(env = process.env) {
  const info = legalInfo(env);
  const content = JSON.stringify({ version: info.version, updatedOn: info.updatedOn, consent: info.consent, documents: info.documents });
  return { version: info.version, content, sha256: crypto.createHash('sha256').update(content).digest('hex') };
}
