# Auditoría legal de C-Arm Master (2026-12-15)

Revisión del curso y del proyecto frente a la norma colombiana y a las licencias de lo que usa. Sigue la revisión legal del 2026-12-01 ([`AUDITORIA.md`](../../AUDITORIA.md) §6, hallazgos L-01 a L-17): la vuelve a verificar y agrega lo que cambió desde entonces (coordinadores, administradores desde el panel, correos, analítica por caso, rediseño de la portada) y lo que esa revisión no cubrió (licencias, términos de los proveedores de contenido, telemetría, publicidad del curso).

> **No es asesoría jurídica.** Es una lista técnica y documentada para que el abogado decida más rápido. Las normas se verificaron en internet el 2026-12-15 (fuentes al final); donde las fuentes no coinciden o no se pudo leer el texto oficial, se dice. Los documentos legales siguen en borrador (`LEGAL_DRAFT = true`) hasta su revisión.

**Cómo se revisó:** lectura completa de los textos legales ([`server/config/legalDocuments.js`](../server/config/legalDocuments.js)), la constancia, la portada, los correos y los flujos de autorización; comprobación en el código de lo que prometen (cookies, almacenamiento del navegador, terceros, registros, respaldos, conservación); análisis de licencias de las dependencias de npm (`license-checker`), de los paquetes y recursos de Unity y de los modelos; inspección del build WebGL descomprimido en busca de llamadas a servicios externos; y consulta de la norma y de los términos de HeyGen, Unity y Piper.

---

## 1. Resumen

**Lo esencial está bien.** El dato biométrico es opcional y tiene alternativa, no hay rastreadores ni scripts de terceros, los modelos de reconocimiento facial se sirven desde el propio servidor, el simulador no envía datos a Unity, la conservación está programada, la política tiene el contenido que exige el Decreto 1377 y todas las dependencias tienen licencias permisivas.

**Lo que hay que corregir antes de abrir a estudiantes** (🔴/🟠 abajo): la portada volvió a decir «certificado» y no avisa que es educación informal; los textos llaman «coordinador» a quien presta el curso, cuando hoy hay administradores de SKILLSUP y coordinadores de las instituciones; revocar la autorización biométrica es más difícil que darla; los videos no dicen que el presentador es generado con IA (lo exigen los términos de HeyGen); la alternativa sin biometría depende de «disponibilidad»; y falta la evaluación de impacto del reconocimiento facial que pide la SIC.

| ID | Sev. | Hallazgo | Quién actúa |
| :--- | :--- | :--- | :--- |
| L-18 | 🟠 | La portada dice «Recibes tu certificado» (regresión de L-03) y no avisa que es educación informal sin título | Código |
| L-19 | 🟠 | El Decreto 1075 prevé para la educación informal una «constancia de asistencia»; la nuestra es «de aprobación» | Abogado (y código) |
| L-20 | 🟠 | Los textos no distinguen administradores (SKILLSUP) de coordinadores (institución); «solo los coordinadores ven la información» ya no es cierto | Código |
| L-21 | 🟡 | Datos del personal (administradores y coordinadores): sin lista, finalidad ni plazo de conservación | Código |
| L-22 | 🟠 | La autorización biométrica se da con un clic y se revoca solo por correo | Código |
| L-23 | 🟠 | La alternativa sin biometría está «sujeta a disponibilidad», sin plazo garantizado | SKILLSUP |
| L-24 | 🟠 | Falta la evaluación de impacto (EIPD) del reconocimiento facial (Circular Externa 002 de 2024 de la SIC) | SKILLSUP (borrador: código) |
| L-25 | 🟠 | La videollamada: no se dice qué plataforma se usa ni si se graba | SKILLSUP y código |
| L-26 | 🟡 | La política mezcla «transmisión» a encargados con «transferencia» internacional | Código y abogado |
| L-27 | 🟠 | Los datos llegan de la institución antes de la autorización del estudiante, y los correos no enlazan la política | Código y contrato |
| L-28 | 🟡 | La política promete copias cifradas, pero el cifrado de `backup.sh` es opcional | Código |
| L-29 | 🟠 | HeyGen: el plan gratuito prohíbe el uso comercial y los términos exigen declarar el uso de IA; los videos no lo dicen | SKILLSUP y código |
| L-30 | 🟡 | Videos provisionales con la voz de Piper `es_MX-claude-high`: origen de las grabaciones sin verificar | SKILLSUP |
| L-31 | 🟡 | Unity Personal solo con menos de 200 000 USD de ingresos y financiación en 12 meses | SKILLSUP |
| L-32 | 🟡 | Registro Nacional de Bases de Datos: obligatorio solo con activos de más de 100 000 UVT | SKILLSUP |
| L-33 | 🟡 | Responsabilidad demostrada: manual interno, área responsable y confidencialidad del personal | SKILLSUP |
| L-34 | 🟡 | «Normativa: Resolución 1811 de 2025» en la portada puede leerse como que el curso cumple esa norma | Código |
| L-35 | ⚪ | Marca «C-Arm Master» sin verificar ante la SIC | SKILLSUP |
| L-36 | ⚪ | Derecho de cita de la guía ACHS en las lecturas | Abogado y contenido |
| L-37 | ⚪ | Los reportes de problemas son texto libre y pueden traer datos de salud | Código |

### Estado al cierre del 2026-12-15

Las correcciones de código se aplicaron el mismo día (textos en la versión `2026-12-15-borrador`), con estas decisiones de SKILLSUP:

| ID | Estado |
| :--- | :--- |
| L-18 | ✅ «Recibes tu constancia» y leyenda de educación informal en la portada, los términos y la constancia |
| L-19 | ✅ Decidido: se conserva «Constancia de aprobación». El curso es educación informal por su intensidad, pero tiene el respaldo académico de la Universidad EAFIT. ⏳ Si la portada o la constancia van a nombrar a EAFIT, hacerlo en los términos del convenio (uso del nombre y del logo) |
| L-20, L-21 | ✅ Roles definidos en la política, sección «Personal que administra el curso» y anonimización del personal 2 años después de desactivada la cuenta |
| L-22 | ✅ Botón «Retirar mi autorización» en «Mi progreso» |
| L-23 | ✅ Decidido: quien no autoriza el dato biométrico escribe a SKILLSUP (o lo elige al registrarse) y un administrador programa la videollamada en un plazo máximo de **20 días hábiles**; si el estudiante no puede ese día, queda para la siguiente programación. Sin «sujeta a disponibilidad» |
| L-25 | ⏳ El proveedor de videollamada figura entre los encargados como «[pendiente]»; falta decidir cuál y si se graba |
| L-26 | ✅ Redactado como transmisión a encargados con contrato. ⏳ Nombres y países de los proveedores |
| L-27 | ✅ Aviso de privacidad con enlace a `/privacidad` en todos los correos. ⏳ Cláusula en el contrato con cada institución |
| L-28 | ✅ `backup.sh` no corre sin la clave de cifrado |
| L-29 | ✅ Los videos de HeyGen y las voces de ElevenLabs se generaron con planes de pago. Rótulo «Video generado con inteligencia artificial» bajo cada video |
| L-34 | ✅ «Referencias», con la aclaración de que no es el curso de protección radiológica |
| L-37 | ✅ El formulario y la política piden no incluir datos sensibles |
| L-24 | 📝 Borrador en [`legal/EIPD_RECONOCIMIENTO_FACIAL.md`](legal/EIPD_RECONOCIMIENTO_FACIAL.md), para revisión del abogado y aprobación |
| L-33 | 📝 Borrador del manual interno en [`legal/MANUAL_INTERNO_DATOS.md`](legal/MANUAL_INTERNO_DATOS.md), con el protocolo de incidentes, el compromiso de confidencialidad y los registros |
| L-30 a L-32, L-35, L-36 | ⏳ Sin cambios: siguen como se describen abajo |

`submitAnalytics` del proyecto de Unity se dejó igual: el build no contiene direcciones de servicios de Unity (L-31). El `package.json` de la raíz ahora declara `"license": "UNLICENSED"` y `"private": true`.

---

## 2. Seguimiento de la revisión del 2026-12-01

| ID | Estado al 2026-12-15 |
| :--- | :--- |
| L-01 Biometría como condición | ✅ Sigue resuelto: la modalidad por videollamada existe y ninguna parte del curso exige el vector. Ver L-23 sobre su plazo |
| L-02 Supervisión robusta | ✅ El servidor compara la identidad |
| L-03 Constancia, no certificado | ⚠️ **Regresión en la portada** (L-18). La constancia, las preguntas frecuentes y el resto del curso dicen «constancia» |
| L-04 Norma chilena | ✅ Textos. ⏳ Sigue pendiente que un experto confirme las cifras atribuidas a la Res. 1811 de 2025, regenerar los PDF de las lecturas y `npm run seed:questions` en producción |
| L-05 Papel de la institución | ✅ Texto. ⏳ Contrato con cada institución (ver L-27) |
| L-06 Conservación | ✅ Programada para estudiantes. Falta el personal (L-21) |
| L-07 IP en registros | ✅ Caddy rota a 30 días; el backend no escribe la IP en sus registros; el límite de intentos usa la IP solo en memoria |
| L-08 Debido proceso | ✅ |
| L-09 Incidentes | ✅ Compromiso en la política. ⏳ Protocolo interno y RNBD (L-32, L-33) |
| L-10 Accesibilidad | ✅ Ajustes razonables. ⏳ Subtítulos VTT |
| L-11 Origen de los contenidos | ✅ Atlas rotulado como IA. ⏳ Plan comercial de HeyGen y rótulo en los videos (L-29) |
| L-12 Nota en la verificación | ✅ No se muestra |
| L-13 Archivo de versiones | ✅ `legal_document_versions` con SHA-256 |
| L-14 a L-17 | ✅ |

---

## 3. Hallazgos nuevos

### L-18 🟠 La portada dice «certificado» y no avisa que es educación informal
La portada rediseñada dice **«Recibes tu certificado»** ([`client/src/app/page.js`](../client/src/app/page.js), pasos del curso). La revisión L-03 cambió «certificado» por «constancia» en todo el curso porque «certificado» sugiere aptitud ocupacional. Además, el **Decreto 1075 de 2015, art. 2.6.6.8**, exige que la promoción de un curso de educación informal (menos de 160 horas; este tiene 8) indique que es educación informal y que no conduce a título ni a certificado de aptitud ocupacional. La portada es publicidad del curso y no lo dice.

**Corrección:** «Recibes tu constancia», y una línea visible en la portada, en los términos y en la constancia: «Curso de educación informal (Decreto 1075 de 2015). No conduce a título ni a certificado de aptitud ocupacional.»

### L-19 🟠 «Constancia de aprobación» frente a «constancia de asistencia»
Según el mismo artículo, la educación informal «solo dará lugar a la expedición de una constancia de asistencia». La constancia actual se titula «Constancia de aprobación» y dice que la persona «cursó y aprobó». Aprobar un examen no convierte el curso en educación para el trabajo, pero el título debe decidirlo el abogado. Opciones: «Constancia de asistencia y aprobación» (común en el mercado) o «Constancia de asistencia», con el resultado del examen en el cuerpo. Cualquiera de las dos es un cambio de una línea en [`server/utils/certificate.js`](../server/utils/certificate.js).

### L-20 🟠 Administradores y coordinadores
Desde el 2026-12-14 hay tres roles: **administrador** (personal de SKILLSUP, panel completo, se crean desde el panel), **coordinador** (personal de la institución, solo sus promociones) y estudiante. Los textos se escribieron cuando solo había «coordinador», y lo usan para todo:
* «solo los coordinadores del curso ven la información de los estudiantes» (Seguridad): también la ven los administradores;
* «el coordinador del curso ve tu progreso… y puede generar informes de la promoción para tu institución» (Finalidades) y «con la institución… por medio de su coordinador» (Terceros): mezclan a SKILLSUP con la institución;
* «la cuenta la crea el coordinador de tu institución» y «el coordinador puede desactivar tu cuenta» (Términos): también lo hace el administrador;
* las decisiones sobre reportes, intentos adicionales y sanciones las toman ambos.

**Corrección:** definir los dos roles en la política («administradores: personal de {responsable}»; «coordinadores: personas que designa tu institución, que solo ven a los estudiantes de sus promociones») y ajustar cada frase.

### L-21 🟡 Datos del personal
La política dice que aplica también a los coordinadores, pero no lista sus datos (nombre, correo, último ingreso, promociones asignadas y la bitácora de sus acciones), ni para qué se usan (control de acceso y trazabilidad), ni cuánto se conservan. El trabajo de conservación ([`server/services/retention.js`](../server/services/retention.js)) solo trata cuentas con `role = 'student'`: una cuenta de personal desactivada se conserva sin plazo. **Corrección:** un apartado «Personal que administra el curso» y un plazo (por ejemplo, mientras la cuenta esté activa y 2 años después de desactivada, anonimizando el nombre y el correo y conservando la bitácora asociada al identificador), aplicado por el mismo trabajo diario.

### L-22 🟠 Revocar la autorización biométrica
La autorización se da con una casilla en el registro; revocarla exige escribir un correo y esperar a que un administrador use «Eliminar dato biométrico». El **Decreto 1377 de 2013, art. 9** (compilado en el Decreto 1074 de 2015) pide mecanismos gratuitos y de fácil acceso para revocar y suprimir. **Corrección:** un botón «Retirar mi autorización biométrica» en «Mi progreso», que borre el vector, registre la revocación en `data_consents` y pase al estudiante a la modalidad por videollamada (reutiliza el servicio del administrador).

### L-23 🟠 La alternativa sin biometría tiene que ser real
La SIC sancionó en 2025 a Mercado Libre por exigir reconocimiento facial para acceder a las cuentas y, en la Resolución 52185 de 2025, a administraciones que condicionaban el ingreso a datos biométricos. El criterio es que la biometría exige autorización previa, expresa e informada **y una alternativa** para quien no la quiera. La plataforma la ofrece, pero los textos la dejan «sujeta a la disponibilidad» de SKILLSUP «dentro de los 30 días». Si en la práctica la videollamada tarda más, la persona no termina a tiempo con su promoción o no hay auditores, la alternativa deja de ser equivalente y el consentimiento deja de ser libre. **Decisión de SKILLSUP:** comprometer un plazo cierto (por ejemplo, 10 días hábiles desde la solicitud), quitar «sujeta a disponibilidad» y asegurar que la promoción no cierre antes para quien espera su videollamada. El panel ya tiene la alerta «Videollamada por programar».

### L-24 🟠 Evaluación de impacto del reconocimiento facial
La **Circular Externa 002 de 2024** de la SIC (lineamientos para datos personales en sistemas de inteligencia artificial) pide análisis de riesgos y evaluaciones de impacto en protección de datos antes de usar sistemas de IA que puedan afectar derechos, y privacidad desde el diseño. El reconocimiento facial del examen es exactamente eso: dato sensible, decisión automatizada de suspender un intento y efecto en una constancia que la institución puede usar en lo laboral. La plataforma ya tiene muchas de las medidas (cálculo en el navegador, sin fotos, cifrado, comparación en el servidor, revisión humana de toda suspensión, eliminación a los 30 días), pero no hay un documento que las evalúe. **Corrección:** redactar la EIPD (finalidad, necesidad y proporcionalidad, riesgos, medidas, riesgo residual, revisión). Se puede preparar un borrador desde el código para que SKILLSUP y el abogado lo completen.

### L-25 🟠 La videollamada
En la modalidad sin biometría, un tercero (la plataforma de videollamada) trata la imagen y la voz del estudiante, y la política no lo nombra entre los encargados ni dice si la llamada se graba. La plataforma solo guarda la fecha y el nombre del auditor. **Decisión de SKILLSUP:** qué plataforma se usa (y su país) y si se graba. Lo recomendable es no grabar. Después, una línea en «Dato biométrico» y en «Con quién compartimos los datos».

### L-26 🟡 Transmisión y transferencia
La política dice que, si un proveedor guarda los datos fuera de Colombia, «la transferencia se hará a países con un nivel adecuado… o con tu autorización expresa». Enviar datos a un proveedor de hospedaje o de correo que actúa por cuenta de SKILLSUP es una **transmisión** a un encargado (Decreto 1377, arts. 24 y 25): se ampara con un contrato de transmisión, no con el examen de país adecuado del art. 26 de la Ley 1581, que es para las **transferencias** a otro responsable. **Corrección:** redactarlo como transmisión con contrato, y conservar la frase de transferencia solo si algún dato pasa a otro responsable en el exterior. Sigue pendiente nombrar los proveedores y su país cuando se contraten.

### L-27 🟠 Los datos llegan antes de la autorización
El administrador o el coordinador matricula al estudiante con su nombre, correo y documento (individual o por CSV), y la plataforma le envía el correo de activación. El estudiante autoriza el tratamiento después, al registrarse. Mientras tanto, SKILLSUP ya trata datos que recibió de la institución. Esto es normal en un modelo B2B, pero necesita dos cosas:
1. **Contrato con cada institución** (ya pendiente en L-05) donde la institución garantice que informó a su personal y tiene base para entregar esos datos a SKILLSUP para la matrícula.
2. **Aviso de privacidad en el primer contacto:** ningún correo enlaza `/privacidad` ni `/terminos` (revisado en [`server/services/emailService.js`](../server/services/emailService.js)). El correo de activación debería decir quién es el responsable, para qué se usaron sus datos y dónde está la política.

### L-28 🟡 Copias de seguridad cifradas
La política promete «copias de seguridad cifradas», pero [`deploy/backup.sh`](../deploy/backup.sh) solo cifra si se define `BACKUP_PASSPHRASE_FILE`. **Corrección:** que en producción el respaldo no corra sin clave (con un mensaje claro: el monitor de respaldos de la guía avisa si falla), o que la verificación del despliegue lo revise.

### L-29 🟠 HeyGen: plan comercial y declaración de IA
Según los términos de HeyGen (revisados el 2026-12-15): con el **plan gratuito** el contenido solo puede usarse con fines personales y no comerciales; con los planes de pago (Creator, Pro, Business) el usuario es dueño de lo que genera. Además, quien publica el contenido **debe declarar de forma proactiva** que se creó con inteligencia artificial, y HeyGen no garantiza que esté libre de reclamos de terceros. El atlas ya está rotulado como IA, y los términos del curso lo dicen en general, pero **los videos no tienen un rótulo visible**. **Corrección:** confirmar que los videos se generaron con una cuenta de pago (pendiente de L-11), y una línea bajo cada video: «Presentador y voz generados con inteligencia artificial.»

### L-30 🟡 Voz de los videos provisionales
Los videos provisionales (m4_v3 y m5_v1 a m5_v3) se narraron con Piper y la voz `es_MX-claude-high`. Su ficha indica licencia Apache-2.0 para el conjunto de datos, que viene de un espacio comunitario de Hugging Face que no muestra quién grabó la voz ni con qué permiso. Para una demostración a inversionistas el riesgo es bajo; para el lanzamiento comercial, conviene reemplazarlos por los videos definitivos de HeyGen, como ya está previsto.

### L-31 🟡 Unity Personal
Unity Personal solo se puede usar si la organización tiene menos de 200 000 USD de ingresos y fondos recaudados en los últimos 12 meses; por encima se necesita Unity Pro. En Unity 6 la pantalla «Made with Unity» es opcional también en Personal, así que quitarla es válido. El build no envía estadísticas a Unity: los servicios de analítica y de reportes de fallos están apagados y el build descomprimido no contiene direcciones de servicios de Unity. **Acción de SKILLSUP:** revisar el umbral cada año (o al recibir inversión).

### L-32 🟡 Registro Nacional de Bases de Datos
La inscripción en el RNBD es obligatoria para sociedades con activos totales de más de 100 000 UVT (Decreto 090 de 2018). Si SKILLSUP no llega a ese umbral no está obligada a inscribirse, pero el aviso de incidentes a la SIC dentro de los 15 días hábiles sigue aplicando y la política ya lo promete. **Acción de SKILLSUP:** confirmar con su contador el valor de los activos.

### L-33 🟡 Responsabilidad demostrada
La Ley 1581 (art. 17, lit. k) exige un manual interno de políticas y procedimientos, y el Decreto 1377 (art. 23), una persona o área que atienda a los titulares. La plataforma tiene los medios técnicos (roles, bitácora, conservación, archivo de versiones), pero faltan los documentos de la organización:
* manual interno (quién responde las solicitudes, en qué plazo, cómo se registra);
* protocolo de incidentes (ya pendiente en L-09);
* acuerdo de confidencialidad o cláusula en el contrato para los coordinadores de las instituciones y los administradores, que ven datos de terceros;
* capacitación breve del personal (el manual del administrador sirve de base).

### L-34 🟡 La Resolución 1811 de 2025 en la portada
La portada tiene una ficha «Normativa: Resolución 1811 de 2025 del Ministerio de Salud de Colombia y recomendaciones de la ICRP». La resolución (4 de septiembre de 2025, vigente desde marzo de 2026) reglamenta el uso de equipos de radiación ionizante y exige, entre otras cosas, una constancia de formación en protección radiológica a cierto personal. Un lector puede entender que este curso la cumple. Los términos y la constancia ya aclaran que no; la portada no. **Corrección:** «Referencias: Resolución 1811 de 2025 (MinSalud) y recomendaciones de la ICRP. No es el curso de protección radiológica que exige esa resolución.»

### L-35 ⚪ Marca
No hay constancia de que «C-Arm Master» esté registrada o se haya buscado en la SIC (clases 9 y 41). Conviene buscar antecedentes antes de invertir en la marca.

### L-36 ⚪ Guía ACHS en las lecturas
Las lecturas citan el Manual de Seguridad Radiológica de la ACHS como guía de referencia. El derecho de cita (Ley 23 de 1982, art. 31) permite fragmentos con la fuente, no reproducir tablas o capítulos enteros. Conviene que quien redactó las lecturas confirme que no hay transcripciones extensas.

### L-37 ⚪ Texto libre en los reportes
Los reportes de problemas son texto libre y un estudiante puede contar algo de su salud («no pude seguir por una migraña»). No es un riesgo grande, pero la política podría pedir no incluir datos sensibles en los reportes, y el formulario recordarlo con una línea.

---

## 4. Licencias y procedencia

| Qué | Licencia | Comentario |
| :--- | :--- | :--- |
| Dependencias del servidor (npm, producción, 167 paquetes) | MIT, ISC, BSD, Apache-2.0, MIT-0 | Sin licencias recíprocas |
| Dependencias del cliente (36 paquetes) | MIT, Apache-2.0, ISC, BSD, 0BSD; `caniuse-lite` CC-BY-4.0 | `caniuse-lite` son datos de compilación: no llegan al usuario |
| `sharp` (imágenes de Next.js) | Apache-2.0 y libvips LGPL-3.0 | La LGPL obliga al distribuir; un servicio en servidores propios no distribuye |
| `@vladmandic/face-api` y sus modelos | MIT | Los modelos se sirven desde `/models` del propio servidor |
| Unity (URP, uGUI, Input System, TextMesh Pro) | Unity Companion License / Unity Terms | Ver L-31 |
| Fuente LiberationSans (TextMesh Pro) | SIL Open Font License | Uso permitido en el build |
| Sonidos del simulador | Sintetizados en el proyecto | Sin terceros |
| Imágenes del atlas y videos con avatar | HeyGen, plan de pago requerido | Ver L-29 |
| Voz de los videos provisionales | Piper (MIT), voz `es_MX-claude-high` (Apache-2.0 según su ficha) | Ver L-30 |
| Fuentes de la web | Las del sistema | No se descargan fuentes web |

**Terceros desde el navegador del estudiante:** ninguno. No hay analítica, publicidad, fuentes, CDN ni scripts externos; los modelos de reconocimiento facial y el simulador se sirven desde el propio dominio. La política («No usamos cookies de publicidad ni de analítica de terceros») es exacta.

**Cookies y almacenamiento:** una cookie de sesión de 12 horas; `sessionStorage` con las respuestas y las opciones descartadas del examen en curso; `localStorage` con el recorrido guiado. Coincide con la política.

---

## 5. Lo que está bien

* La política tiene lo que pide el Decreto 1377 (art. 13): responsable, datos, finalidades, derechos, área responsable, procedimiento con los plazos de la Ley 1581 (10 y 15 días hábiles), vigencia de la política y de las bases.
* El dato biométrico es opcional, con autorización separada, explicación de que es sensible y de que no es obligatorio, sin fotos ni videos, cifrado y con eliminación programada.
* La aceptación queda registrada por versión (`data_consents`) y el texto de cada versión se archiva con su hash: prueba de la autorización (Decreto 1377, art. 8; Ley 527 de 1999 para la aceptación electrónica).
* Debido proceso en las sanciones y revisión humana de toda suspensión automática.
* La verificación pública muestra lo mínimo (sin nota y con el documento enmascarado), y `robots.txt` evita que los buscadores indexen las páginas de verificación.
* Minimización: la IP solo queda en los registros de acceso de Caddy (30 días); el backend no la escribe.
* La constancia aclara que no es un título ni un curso de protección radiológica.
* El simulador no tiene telemetría.

---

## 6. Qué sigue

**Decisiones de SKILLSUP:** plataforma de videollamada y si se graba (L-25), proveedores de hospedaje y correo (L-26), uso del nombre de EAFIT (L-19), umbrales de Unity y del RNBD (L-31, L-32), marca (L-35).

**Para el abogado:** la revisión de los textos corregidos (versión `2026-12-15-borrador`), el contrato con las instituciones (L-05, L-27), los contratos de transmisión con los proveedores (L-26), y los borradores del manual interno con su protocolo de incidentes (L-33) y de la EIPD (L-24), en `docs/legal/`.

---

## Fuentes consultadas (2026-12-15)

* Resolución 1811 de 2025, MinSalud: [página de radiaciones ionizantes del Ministerio](https://www.minsalud.gov.co/salud/medicamentos-y-tecnologias/Paginas/radiaciones-ionizantes.aspx), [Cerlatam](https://www.cerlatam.com/normatividad/minsalud-resolucion-u0001811-de-2025-4-sep-2025/), [Consultorsalud](https://consultorsalud.com/resolucion-1811-minsalud-proteccion-radiologica/), [Gobernación de Boyacá](https://www.boyaca.gov.co/secretaria-de-salud-de-boyaca-hace-llamado-a-las-ips-que-prestan-servicios-de-radiacion-ionizante-rayos-x-para-que-tramiten-la-licencia-de-prestacion-de-servicios/). Las fuentes difieren en la fecha exacta de entrada en vigencia (marzo de 2026); confirmar en el Diario Oficial.
* Circular Externa 002 de 2024 de la SIC (IA y datos personales): [texto en la sede electrónica de la SIC](https://sedeelectronica.sic.gov.co/sites/default/files/normativa/Circular%20Externa%20No.%20002%20del%2021%20de%20agosto%20de%202024.pdf), [normograma de Cancillería](https://cancilleria.gov.co/normograma/compilacion/docs/circular_superindustria_0002_2024.htm), [resumen de Holland & Knight](https://www.hklaw.com/es/insights/publications/2024/08/lineamientos-sobre-el-tratamiento-de-datos-personales-en-inteligencia).
* Biometría y SIC: [sanciones 2025 de la SIC](https://www.sic.gov.co/sanciones-proteccion-datos-personales-2025), [sanción a Mercado Libre (El Tiempo)](https://www.eltiempo.com/economia/empresas/sic-anuncia-millonaria-sancion-a-mercado-libre-por-exigir-datos-biometricos-para-el-acceso-a-la-plataforma-3452096), [Resolución 52185 de 2025 (Portea)](https://www.portea.com.co/blog/datos-biometricos-conjuntos/).
* Decreto 1075 de 2015, educación informal: [normograma de Cancillería](https://www.cancilleria.gov.co/sites/default/files/Normograma/docs/decreto_1075_2015_pr047.htm), [Secretaría de Educación de Bogotá](https://reaperturagradual.educacionbogota.edu.co/sites/default/files/NORMATIVIDAD_EDUCACION_INFORMAL.pdf).
* Decreto 1377 de 2013: [Función Pública](https://www.funcionpublica.gov.co/eva/gestornormativo/norma.php?i=53646), [Alcaldía de Bogotá](https://www.alcaldiabogota.gov.co/sisjur/normas/Norma1.jsp?i=53646).
* RNBD y Decreto 090 de 2018: [Función Pública](https://www.funcionpublica.gov.co/eva/gestornormativo/norma_pdf.php?i=85039), [Holland & Knight](https://www.hklaw.com/publications/Nuevos-Requisitos-para-el-Registro-Nacional-de-Bases-de-Datos-en-Colombia-08-15-2018/), [Deloitte 2025](https://www2.deloitte.com/content/dam/Deloitte/co/Documents/legal/Registro-Nacional-de-Bases-de-Datos-2025.pdf).
* HeyGen: [precios](https://www.heygen.com/pricing), [términos de servicio](https://www.heygen.com/terms).
* Unity Personal: [Unity Personal](https://unity.com/products/unity-personal), [cambios de planes y precios](https://unity.com/pricing-updates).
* Voz de Piper: [ficha de `es_MX-claude-high`](https://huggingface.co/rhasspy/piper-voices/tree/main/es/es_MX/claude), [espacio del conjunto de datos](https://huggingface.co/spaces/HirCoir/Piper-TTS-Spanish).
