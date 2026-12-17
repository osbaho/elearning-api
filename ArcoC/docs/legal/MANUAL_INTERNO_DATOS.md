# Manual interno de políticas y procedimientos de protección de datos personales

**Borrador para revisión del abogado y aprobación de SKILLSUP S.A.S.** · Versión 0.1 · 2026-12-15

> Este manual desarrolla la Política de tratamiento de datos que se publica en la plataforma (`/privacidad`) y cumple el deber de adoptar un manual interno de políticas y procedimientos (Ley 1581 de 2012, art. 17, lit. k; Decreto 1377 de 2013, arts. 13 y 26). Es de uso interno: lo deben conocer todas las personas de SKILLSUP y de las instituciones que traten datos del curso C-Arm Master. Los datos técnicos salen de la plataforma al 2026-12-15. **No es asesoría jurídica.**

| | |
| :--- | :--- |
| Responsable del tratamiento | SKILLSUP S.A.S. (razón social, NIT, dirección y contactos en la Política de tratamiento de datos) |
| Oficial de protección de datos | [pendiente: nombre y cargo] |
| Canal de atención a titulares | El correo de contacto de la Política ([pendiente: correo]) y el teléfono que allí figura |
| Aprobó | [pendiente: representante legal] · Fecha: [pendiente] |

---

## 1. Alcance y principios

Aplica a todos los datos personales que SKILLSUP trata con la plataforma C-Arm Master: estudiantes, administradores, coordinadores de las instituciones y contactos de las instituciones. Quien trate datos debe respetar los principios de la Ley 1581 de 2012 (art. 4): legalidad, finalidad, libertad, veracidad, transparencia, acceso y circulación restringida, seguridad y confidencialidad.

En la práctica, eso quiere decir:
* usar los datos **solo** para lo que dice la Política (formar al estudiante, supervisar el examen, emitir y verificar la constancia, informar a la institución);
* no sacar datos de la plataforma salvo para una finalidad de la Política (por ejemplo, el informe de una promoción para su institución);
* no compartir capturas de pantalla, CSV ni constancias por canales personales (WhatsApp personal, correo personal, memorias USB);
* ante la duda, preguntar al oficial de protección de datos antes de actuar.

---

## 2. Roles y responsabilidades

| Rol | Quién | Responsabilidades |
| :--- | :--- | :--- |
| **Representante legal** | [pendiente] | Aprueba la Política, este manual y la evaluación de impacto; designa al oficial; responde ante la SIC |
| **Oficial de protección de datos** | [pendiente] | Atiende las solicitudes de los titulares; lleva el registro de solicitudes e incidentes; coordina las respuestas a la SIC; revisa este manual cada año; capacita al personal |
| **Administradores** (personal de SKILLSUP con cuenta en el panel) | Los que se crean en 🛡️ Administradores | Gestionan matrículas, promociones, alertas, reportes y videollamadas; corrigen datos a pedido; aplican la revocación biométrica; avisan al oficial de cualquier incidente o solicitud de derechos |
| **Coordinadores** (personal de la institución) | Los que se crean en el panel, limitados a sus promociones | Lo mismo que los administradores, pero solo con sus estudiantes; guardan reserva; avisan a SKILLSUP de incidentes y solicitudes |
| **Desarrollo y operación** | [pendiente: persona o proveedor] | Mantiene la seguridad técnica: claves, respaldos cifrados, actualizaciones, registros; ejecuta lo que el oficial pida sobre los datos (por ejemplo, una supresión anticipada) |
| **Encargados externos** | Hospedaje, correo y videollamada [pendiente: proveedores] | Tratan datos solo por cuenta de SKILLSUP, bajo contrato de transmisión (sección 8) |

**Compromiso de confidencialidad.** Antes de recibir una cuenta en el panel, cada administrador y coordinador firma (o acepta en su contrato) un compromiso de reserva sobre los datos que ve, que sigue vigente al terminar la relación. Modelo en el anexo A.

---

## 3. Inventario de bases de datos

Todas viven en la base de la plataforma (PostgreSQL en producción). Los plazos los aplica la tarea diaria de conservación (`server/services/retention.js`).

| Base | Titulares | Datos | Finalidad | Plazo de conservación |
| :--- | :--- | :--- | :--- | :--- |
| Estudiantes | Personal de salud matriculado | Nombre, correo, tipo y número de documento, institución, promoción, contraseña (solo su hash) | Dar acceso al curso y emitir la constancia | Actividad: 2 años después del cierre de la promoción; sin constancia, la identidad se anonimiza entonces |
| Avance y evaluaciones | Estudiantes | Videos vistos, partidas de los minijuegos, intentos del examen, puntos, práctica presencial | Acompañar y evaluar | 2 años después del cierre de la promoción |
| **Dato biométrico** | Estudiantes que lo autorizan | Vector facial cifrado | Verificar la identidad en el examen | 30 días después de aprobar o del cierre de la promoción, o al revocarlo. Ver la [evaluación de impacto](EIPD_RECONOCIMIENTO_FACIAL.md) |
| Supervisión del examen | Estudiantes | Eventos y suspensiones | Integridad del examen y debido proceso | `EXAM_LOG_RETENTION_DAYS` (365 recomendado) |
| Constancias | Estudiantes que aprueban | Nombre, documento, curso, fecha, código | Verificar la constancia | 10 años desde la emisión (Código de Comercio, art. 60) |
| Autorizaciones | Estudiantes | Versión aceptada, fecha, origen, revocación | Probar la autorización (Decreto 1377, art. 8) | Mientras exista la cuenta y el plazo de la constancia |
| Comunicaciones y soporte | Estudiantes | Correos enviados, reportes, respuestas, alertas | Soporte y seguimiento | 2 años después del cierre de la promoción |
| Personal | Administradores y coordinadores | Nombre, correo, promociones, último ingreso, bitácora de acciones | Control de acceso y trazabilidad | 2 años después de desactivada la cuenta; se anonimizan nombre y correo |
| Registros técnicos | Cualquier visitante | Dirección IP en los registros de acceso del servidor | Seguridad | 30 días |
| Copias de seguridad | Todos | Copia cifrada de la base | Continuidad | `BACKUP_KEEP_DAYS` (14 por defecto) |

**Registro Nacional de Bases de Datos:** SKILLSUP debe inscribirlas si sus activos superan 100 000 UVT (Decreto 090 de 2018). [pendiente: confirmar con el contador]. Aunque no esté obligada, este inventario sirve de registro interno.

---

## 4. Autorización

* El estudiante autoriza en su primer ingreso: términos de uso y Política (obligatorios), y por separado el dato biométrico (opcional, con la alternativa por videollamada).
* La plataforma guarda cada aceptación con su versión y fecha (`data_consents`) y archiva el texto de cada versión con su huella SHA-256. **Esa es la prueba de la autorización:** no se borra mientras haya que responder por la cuenta o la constancia.
* Cuando cambian los textos (nueva `LEGAL_VERSION`), el estudiante debe aceptarlos otra vez antes de seguir.
* Los datos de matrícula (nombre, correo, documento) los entrega la institución antes de que el estudiante autorice. El contrato con la institución debe decir que ella informó a su personal y tiene base para entregarlos (sección 8). Cada correo de la plataforma lleva el aviso de privacidad.
* El personal no se matricula sin contrato o autorización de su institución.

---

## 5. Atención de consultas y reclamos

Plazos de la Ley 1581 de 2012 (arts. 14 y 15), en **días hábiles** contados desde que se recibe la solicitud:

| Tipo | Plazo | Prórroga |
| :--- | :--- | :--- |
| **Consulta** (qué datos tenemos, para qué) | 10 días | 5 días más, avisando el motivo antes de vencer |
| **Reclamo** (corregir, actualizar, suprimir, revocar, o queja por incumplimiento) | 15 días | 8 días más, avisando el motivo antes de vencer |
| Reclamo incompleto | Se pide completarlo dentro de los 5 días siguientes; si pasan 2 meses sin respuesta, se entiende desistido | — |

### 5.1 Procedimiento
1. **Recibir.** Las solicitudes llegan al correo de contacto, por teléfono o como reporte en la plataforma. Quien la reciba la reenvía al oficial **el mismo día**.
2. **Registrar.** El oficial la anota en el registro de solicitudes (anexo B): fecha, titular, tipo, canal, plazo.
3. **Verificar la identidad.** Responder solo al correo registrado en la cuenta o pedir una prueba razonable. Nunca dar datos por teléfono a quien no se identifique.
4. **Resolver,** según el tipo:
   * **Consulta:** responder con los datos de la ficha del estudiante (datos de la cuenta, avance, examen, autorizaciones). «Mi progreso» ya le muestra casi todo; la respuesta puede remitir a esa página y completar lo que falte.
   * **Corrección o actualización:** en el panel, **⚙️ Gestionar** del estudiante, con el motivo (queda en la bitácora).
   * **Revocar la autorización biométrica:** el estudiante puede hacerlo solo, con **Retirar mi autorización** en «Mi progreso»; si lo pide por correo, un administrador usa **🗑️ Eliminar dato biométrico** en la ficha, con el motivo. En ambos casos el examen pasa a videollamada y se programa en máximo 20 días hábiles.
   * **Supresión de todos los datos o revocación total:** procede salvo que exista un deber legal o contractual de conservarlos (por ejemplo, el registro de una constancia ya emitida, que se conserva 10 años). Desactivar la cuenta en el panel y pedir a desarrollo y operación la anonimización anticipada. *Hoy el panel no tiene un botón para anonimizar antes de plazo: es una mejora pendiente.*
   * **Queja:** analizar con el responsable del área y responder con las medidas tomadas.
5. **Responder** por escrito, dentro del plazo, al mismo canal. Si se niega algo, explicar por qué y recordar que puede acudir a la SIC.
6. **Cerrar** la solicitud en el registro con la fecha de respuesta.

---

## 6. Seguridad de la información

Medidas técnicas ya implementadas (ver `DOCUMENTATION.md`, `docs/GUIA_DE_MONTAJE.md` y `GUIA_DEL_SERVIDOR.md`):
* acceso por roles; los coordinadores solo ven sus promociones; bitácora de cada acción del panel;
* contraseñas con hash; sesiones de 12 horas; límites de intentos por persona;
* vector facial cifrado (AES-256-GCM) con clave fuera de la base;
* HTTPS obligatorio; cabeceras de seguridad; sin scripts de terceros;
* respaldos diarios **cifrados** (el script no corre sin la clave), con prueba de restauración;
* borrado y anonimización automáticos según los plazos.

Reglas para las personas:
* las claves (`BIOMETRIC_ENCRYPTION_KEY`, `INTEGRITY_SIGNING_KEY`, la de los respaldos, las de la base) se guardan en un gestor de contraseñas, nunca en correos, chats ni en el repositorio;
* cada persona tiene su propia cuenta; no se comparten cuentas;
* al terminar la relación con un administrador o coordinador, se **desactiva su cuenta el mismo día**;
* los CSV y PDF descargados del panel se guardan solo en equipos de la organización y se borran cuando dejan de servir;
* equipos con bloqueo de pantalla y disco cifrado.

---

## 7. Incidentes de seguridad

Un incidente es cualquier acceso, pérdida, alteración o divulgación no autorizada de datos personales (por ejemplo: un CSV enviado a quien no era, una cuenta del panel comprometida, una filtración en el proveedor de hospedaje).

1. **Detectar y avisar:** quien lo note avisa al oficial **de inmediato** (mismo día).
2. **Contener:** desactivar las cuentas comprometidas, cambiar claves, cortar accesos; si hace falta, poner la plataforma en mantenimiento.
3. **Evaluar:** qué datos, cuántos titulares, si incluye el dato biométrico o documentos de identidad, y qué riesgo crea para ellos.
4. **Reportar a la SIC** dentro de los **15 días hábiles** siguientes a la detección, por el Registro Nacional de Bases de Datos (o el canal que la SIC disponga).
5. **Informar a los titulares** afectados cuando el riesgo lo justifique, con lo que pasó y lo que pueden hacer; y a la institución contratante.
6. **Documentar** en el registro de incidentes (anexo B): fecha, descripción, datos afectados, medidas, reporte a la SIC, lecciones.
7. **Corregir** la causa y revisar este manual si hace falta.

---

## 8. Encargados y terceros

| Tercero | Papel | Lo que necesita |
| :--- | :--- | :--- |
| Instituciones contratantes | Responsables de los datos que reciben (informes, resultados) | Contrato con: base para entregar los datos de su personal; uso solo para la formación; no presionar la elección de modalidad del examen; reserva de sus coordinadores |
| Hospedaje del servidor y la base [pendiente] | Encargado | Contrato de transmisión (Decreto 1377, arts. 24 y 25): tratar solo según instrucciones, seguridad, confidencialidad, aviso de incidentes, devolución o borrado al terminar |
| Envío de correos [pendiente] | Encargado | Igual |
| Plataforma de videollamada [pendiente] | Encargado | Igual; y definir si graba (se recomienda no grabar) |

Si un encargado trata datos fuera de Colombia, sigue siendo una transmisión amparada por el contrato. No se transfieren datos a otros responsables en el exterior.

---

## 9. Capacitación y revisión

* Toda persona con cuenta en el panel recibe, antes de usarla, una inducción breve: este manual, el [manual del administrador](../MANUAL_ADMINISTRADOR.md) y el compromiso de confidencialidad.
* El oficial revisa este manual, el inventario y la evaluación de impacto **cada año**, y siempre que cambie la plataforma, un proveedor o la norma.
* Los cambios de los textos legales se hacen en `server/config/legalDocuments.js` con una nueva `LEGAL_VERSION`; la plataforma archiva cada versión.

---

## Anexo A. Modelo de compromiso de confidencialidad

> Yo, ____________________, identificado(a) con ______ No. ____________, en mi calidad de ☐ administrador(a) de SKILLSUP S.A.S. ☐ coordinador(a) designado(a) por ____________________, me comprometo a: (1) usar los datos personales de los estudiantes del curso C-Arm Master solo para gestionar su formación; (2) no copiarlos, divulgarlos ni sacarlos de la plataforma salvo para las finalidades de la Política de tratamiento de datos; (3) no compartir mi cuenta ni mi contraseña; (4) avisar de inmediato a SKILLSUP de cualquier incidente o solicitud de un titular; y (5) mantener esta reserva aun después de terminar mi relación con SKILLSUP o con la institución. Conozco la Política de tratamiento de datos y el Manual interno.
>
> Firma: ______________ Fecha: ______________

## Anexo B. Registros

**Registro de solicitudes de titulares**

| No. | Fecha de recibo | Titular | Canal | Tipo (consulta / corrección / supresión / revocación / queja) | Vence | Fecha de respuesta | Resultado |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| | | | | | | | |

**Registro de incidentes**

| No. | Fecha de detección | Descripción | Datos y titulares afectados | Medidas | Reporte a la SIC (fecha) | Aviso a titulares | Cierre |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| | | | | | | | |
