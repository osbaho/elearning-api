# Manual del administrador — C-Arm Master

Este manual es para la persona que administra el curso de operación del Arco en C desde la plataforma. Explica, paso a paso, cómo matricular estudiantes y cómo usar cada función del panel. No hace falta saber programar para seguirlo.

Si buscas cómo está construida la plataforma (servidor, base de datos, pruebas, despliegue), eso está en [`DOCUMENTATION.md`](../DOCUMENTATION.md). Este manual cita sus secciones cuando hace falta un dato técnico, con la forma «§10.2».

**Última revisión:** 2026-12-14.

---

## Contenido

1. [Lo primero que debes saber](#1-lo-primero-que-debes-saber)
2. [Entrar al panel](#2-entrar-al-panel)
3. [Recorrido por el panel](#3-recorrido-por-el-panel)
4. [Promociones](#4-promociones)
5. [Matricular estudiantes](#5-matricular-estudiantes)
6. [Gestionar a un estudiante](#6-gestionar-a-un-estudiante)
7. [Seguimiento del avance y ficha del estudiante](#7-seguimiento-del-avance-y-ficha-del-estudiante)
8. [Alertas y correos de refuerzo](#8-alertas-y-correos-de-refuerzo)
9. [Reportes de problemas](#9-reportes-de-problemas)
10. [Reabrir un paso o conceder un intento del examen](#10-reabrir-un-paso-o-conceder-un-intento-del-examen)
11. [Práctica presencial en el simulador de realidad virtual](#11-práctica-presencial-en-el-simulador-de-realidad-virtual)
12. [Examen por videollamada](#12-examen-por-videollamada)
13. [Constancias, estándar IES, acta y cierre de la promoción](#13-constancias-estándar-ies-acta-y-cierre-de-la-promoción)
14. [Coordinadores y otros administradores](#14-coordinadores-y-otros-administradores)
15. [Ver el curso como estudiante y estudiantes de prueba](#15-ver-el-curso-como-estudiante-y-estudiantes-de-prueba)
16. [Bitácoras, resumen diario y preparación del lanzamiento](#16-bitácoras-resumen-diario-y-preparación-del-lanzamiento)
17. [Datos personales](#17-datos-personales)
18. [Rutina recomendada](#18-rutina-recomendada)
19. [Problemas frecuentes](#19-problemas-frecuentes)
20. [Lo que no se hace desde el panel](#20-lo-que-no-se-hace-desde-el-panel)

---

## 1. Lo primero que debes saber

**El curso.** Tiene 5 módulos. Cada módulo tiene 3 videos y 3 minijuegos del simulador, en total 30 pasos, que el estudiante hace en orden. Al terminarlos presenta el examen final: 10 preguntas tomadas al azar de un banco de 50, con nota mínima de 90 % y hasta 3 intentos. Para recibir su constancia necesita además **aprobar la práctica presencial** en el simulador de realidad virtual.

**Los roles.**

| Rol | Qué hace |
| :--- | :--- |
| Estudiante | Hace el curso y presenta el examen. |
| Coordinador | Personal de la institución. Acompaña a los estudiantes de las promociones que tú le asignas (sección 14). |
| Administrador | Tú. Ve todas las promociones y tiene todas las funciones del panel. |

**Reglas que no cambian:**

- **Nunca se envían contraseñas.** Cada persona crea la suya con un enlace personal que le llega por correo.
- **Todo queda registrado.** Cada cambio que haces en el panel va a la bitácora con tu nombre, la fecha y, cuando se pide, el motivo. Escribe motivos claros: son la evidencia ante una auditoría.
- **Nada se borra al desactivar.** Desactivar una cuenta corta el acceso, pero conserva el avance y el historial.
- **Los correos de refuerzo no salen solos.** La plataforma detecta a quién conviene escribir, pero el correo solo sale cuando tú (o un coordinador) lo decides.

---

## 2. Entrar al panel

1. Abre la dirección de la plataforma y entra por **Iniciar sesión** (`/login`) con tu correo y tu contraseña.
2. Como administrador, la plataforma te lleva directo al panel (`/admin`). En la esquina superior aparece **Rol Administrador**.

**Si olvidaste tu contraseña:** en la pantalla de inicio de sesión usa **«¿Olvidaste tu contraseña?»** (`/recuperar`). Te llega un enlace para crear una nueva; vence en 1 hora.

**La primera cuenta de administrador** no se crea desde el panel. La crea la persona que instala el servidor, con el comando `npm run seed` y las variables `ADMIN_EMAIL`, `ADMIN_PASSWORD` y `ADMIN_NAME` (§12).

**Las demás se crean desde el panel**, en **🛡️ Administradores** (sección 14.4). Si recibes el proyecto, lo normal es que quien administraba te cree tu cuenta ahí antes de irse; te llega un correo para crear tu contraseña.

---

## 3. Recorrido por el panel

De arriba abajo, el panel tiene:

**Botones de acción** (parte superior):

| Botón | Para qué |
| :--- | :--- |
| ➕ Registrar Estudiante en Promoción | Matricular a una persona (sección 5.1). |
| 👁️ Ver el curso (revisión) | Recorrer el curso como lo ve un estudiante, sin registrar nada (sección 15). |
| 📨 Casos reportados | Problemas que reportaron los estudiantes (sección 9). |
| 📬 Resumen diario | Lo que necesita atención hoy (sección 16). |
| ✉️ Bitácora de Correos | Cada correo enviado y su estado. |
| 📑 Acta Colectiva IES (PDF) | El acta de la promoción seleccionada (sección 13). |
| 📊 Exportar Auditoría (CSV) | La hoja de auditoría para Excel (sección 13). |
| 🧾 Bitácora de Acciones | Todo lo que hizo cada administrador o coordinador. |
| 🗂️ Promociones | Crear y editar promociones (sección 4). |
| 👥 Coordinadores | Crear coordinadores y asignarles promociones (sección 14). |
| 🛡️ Administradores | Crear otras cuentas de administrador, por ejemplo para quien te reemplace (sección 14.4). |
| 📥 Importar CSV | Matricular a muchas personas con un archivo (sección 5.2). |

**🚀 Preparación del lanzamiento:** una tarjeta que dice qué falta para salir a producción (sección 16).

**Filtros:** por promoción (las pastillas con el nombre y el número de estudiantes), por estado de la cuenta (activas, pendientes de activación, desactivadas) y una búsqueda por nombre, correo o documento. Los filtros se aplican a todo lo que ves debajo.

**Indicadores:** total de estudiantes, aprobados, en instrucción, en rezago, nota promedio e incidentes de supervisión. Los estudiantes de prueba no cuentan.

**Tres pestañas:**

- **📋 Auditoría IES:** la tabla oficial de estudiantes, con su avance por módulo, examen, supervisión y estado IES.
- **📈 Seguimiento del avance:** el avance calculado en el servidor, con la nota de cada minijuego (sección 7).
- **🔔 Alertas:** la bandeja de alertas, con el número de pendientes (sección 8).

---

## 4. Promociones

Una promoción (cohorte) es un grupo de estudiantes que hace el curso en las mismas fechas, por ejemplo «Hospital San Rafael — Marzo 2027». Cada estudiante pertenece a una sola.

### 4.1 Crear o editar una promoción

1. Abre **🗂️ Promociones**.
2. En **Nueva promoción** escribe el nombre y, si quieres limitar el acceso, la fecha de inicio y la de cierre. La descripción es opcional.
3. Pulsa **Crear promoción**.

Para cambiar el nombre o las fechas usa **Editar** en la fila de la promoción. Renombrarla mueve a sus estudiantes con ella.

### 4.2 Qué hacen las fechas

| Momento | Qué pasa con el estudiante |
| :--- | :--- |
| Antes de la fecha de inicio | No puede entrar. Se le dice desde qué día tendrá acceso. |
| Entre inicio y cierre (ambos días incluidos) | Hace el curso con normalidad. |
| Después del cierre | Entra en **modo consulta**: ve su avance y descarga su constancia, pero ya no puede ver videos nuevos, jugar ni presentar el examen. |
| Sin fechas | El acceso no tiene restricción. |

Para un estudiante concreto puedes fijar una **fecha individual de inicio** que reemplaza la de la promoción (al matricularlo o en **⚙️ Gestionar**).

Si una persona matricula a alguien sin elegir promoción, queda en **«Promoción 1»**, la promoción por defecto.

> Una promoción **cerrada y sellada** (sección 13.4) ya no se puede editar, no admite matrículas y nadie entra ni sale de ella.

---

## 5. Matricular estudiantes

### 5.1 Uno por uno

1. Pulsa **➕ Registrar Estudiante en Promoción**.
2. Completa el nombre, el correo y la promoción (son obligatorios). El tipo y número de documento, la institución y la fecha individual de acceso son opcionales, pero el documento hace falta para el estándar IES (sección 13.1).
   - En la lista de promociones, **«+ Crear Nueva Promoción...»** crea una nueva sin fechas en el mismo paso.
   - No marques **🧪 Estudiante de prueba** para un estudiante real (sección 15.2).
3. Pulsa el botón de registrar.

**Qué pasa después:**

- La cuenta queda **pendiente de activación**.
- Al estudiante le llega el **correo de bienvenida** con un enlace para crear su contraseña (vence en 7 días y sirve una sola vez), su fecha de acceso y la guía del curso.
- En el panel aparece un aviso con el enlace y el botón **Copiar enlace**. Úsalo si el correo no llega: puedes enviarle el enlace por otro medio. **No lo compartas con nadie más:** quien lo abra crea la contraseña de esa cuenta.

### 5.2 Muchos a la vez (CSV)

1. Abre **📥 Importar CSV** y pulsa **Descargar plantilla**.
2. Completa una fila por estudiante. Las columnas son:

   | Columna | Obligatoria | Ejemplo |
   | :--- | :--- | :--- |
   | `nombre` | Sí | Dra. Ana Pérez |
   | `correo` | Sí | ana.perez@hospital.org |
   | `tipo_documento` | No | CC, CE o Pasaporte |
   | `numero_documento` | No | 1020304050 |
   | `institucion` | No | Hospital San Rafael |
   | `promocion` | No | Promoción 1 |
   | `fecha_inicio` | No | 2027-03-01 (año-mes-día) |

   El separador puede ser `;` o `,`. Guarda el archivo como CSV con codificación UTF-8.
3. **Crea antes las promociones** que usa el archivo: la importación no las crea. En la ventana puedes elegir una **Promoción por defecto** para las filas que no traen la columna `promocion`.
4. Sube el archivo y pulsa **Validar**. Verás cada fila como **Lista** o con su error: correo inválido, correo repetido en el archivo, correo ya registrado, promoción inexistente o sellada.
5. Corrige lo que quieras y pulsa **Matricular**. Se matriculan **solo las filas válidas**; las que tienen error se omiten y quedan en el resultado.

Máximo 500 filas por archivo. Cada estudiante matriculado recibe su correo de bienvenida.

---

## 6. Gestionar a un estudiante

En la tabla de **📋 Auditoría IES**, el botón **⚙️ Gestionar** de cada fila abre una ventana con sus datos y su historial.

| Quieres… | Cómo |
| :--- | :--- |
| Corregir el nombre, el correo, el documento o la institución | Edita el campo, escribe el motivo y pulsa **Guardar cambios**. |
| Cambiarlo de promoción | Elige la nueva promoción y guarda. No se puede mover a nadie desde o hacia una promoción sellada. |
| Cambiar su fecha individual de acceso | Edita la fecha y guarda. Vacía, rige la de la promoción. |
| Que pueda volver a entrar (no activó la cuenta u olvidó la contraseña) | **🔗 Enviar nuevo enlace de activación** o **Enviar enlace para restablecer contraseña**, según el caso. El enlace anterior deja de servir. También se te muestra para copiarlo. |
| Cortarle el acceso | **Desactivar**, con un motivo obligatorio. Se cierran sus sesiones abiertas de inmediato. No se borra nada y deja de recibir recordatorios. |
| Devolverle el acceso | **Reactivar**. |

La parte inferior de la ventana muestra el **historial**: las acciones del personal sobre el estudiante y sus correos con el estado de cada uno.

En la tabla también están:

- **✉️ Reenviar Guía:** vuelve a enviar el correo de bienvenida. Si la cuenta no está activada, incluye un enlace de activación nuevo.
- **🔔 Recordatorio:** envía un correo para que retome el curso. Aparece junto a la marca **⚠️ Rezago (+7d)** cuando lleva más de 7 días sin terminar. Respeta el límite de correos de refuerzo (sección 8.3).

---

## 7. Seguimiento del avance y ficha del estudiante

### 7.1 Pestaña «📈 Seguimiento del avance»

Una fila por estudiante, con los filtros del panel:

- **Avance:** pasos completados de 30, porcentaje y paso actual. Si terminó la malla dice «Examen final», y si aprobó, «Certificado».
- **Alertas** del estudiante (sección 8.1).
- **Una columna por minijuego** con su mejor nivel: **10** perfecta, **5** intermedia, **0** no aprobada, **—** sin partidas, y ✓ si ya lo finalizó. Al pasar el cursor ves el detalle.
- **Puntos de Reserva** y **última actividad**.

La casilla **Solo con alertas** acota la lista (los totales de arriba siguen siendo de todo el filtro).

Desde esta pestaña se abre **📊 Análisis por caso clínico**: por cada minijuego y caso clínico, cuántas partidas lo jugaron, cuántos errores hubo y cuáles fueron los más frecuentes. Un caso marcado con ⚠️ tiene el doble de errores que el promedio de su fase: conviene que lo revise un clínico.

### 7.2 Ficha del estudiante

Se abre con el nombre en el seguimiento o con **📋 Ficha** en la auditoría. Reúne todo sobre una persona:

- Sus datos, el estado de su cuenta y de su promoción, y sus fechas (matrícula, activación, último ingreso).
- Avance por módulo: cada video (visto o empezado) y cada minijuego (nivel, partidas, puntos). **Ver partidas** muestra cada partida con sus errores.
- El examen: cada intento con su estado y nota, y la constancia si aprobó.
- Incidencias de supervisión, correos, reportes y acciones del personal.
- La **línea de tiempo** con todo lo anterior, de lo más reciente a lo más antiguo.
- Las secciones de acción: reabrir pasos (sección 10), práctica presencial (sección 11), examen por videollamada (sección 12) y autorización de datos (sección 17).

---

## 8. Alertas y correos de refuerzo

### 8.1 Qué alertas existen

La plataforma revisa a todos los estudiantes cada vez que abres el panel. Solo genera alertas para cuentas activas, no certificadas y con la promoción abierta.

| Alerta | Cuándo aparece |
| :--- | :--- |
| 🔑 Sin activar | La cuenta lleva 7 días o más sin activarse. |
| 💤 Inactivo | 7 días o más sin actividad. |
| 🐢 Atrasado | Su avance va más de 20 puntos por debajo de lo esperado según las fechas de la promoción. |
| ⏰ Cierre cercano | Su promoción cierra en 7 días o menos. |
| 🎮 Minijuego no aprobado | No aprobó la partida con puntos de una fase o la dejó sin terminar. |
| 📝 Sin intentos de examen | Usó sus 3 intentos sin aprobar. |
| 📹 Videollamada por programar | Presenta el examen por videollamada y no tiene una programada (sección 12). |

### 8.2 Decidir en la bandeja

En la pestaña **🔔 Alertas**, cada alerta pendiente tiene tres botones:

- **✉️ Enviar:** abre la vista previa del correo de refuerzo tal como lo recibirá el estudiante. Confírmalo con **✉️ Enviar**.
- **⏸ Posponer:** la aparta 1, 3, 7, 14 o 30 días. Ese día vuelve a pendientes si sigue vigente.
- **✖ Descartar:** decides no actuar.

Puedes marcar varias con las casillas y decidirlas juntas. La nota es interna: no va en el correo.

Una alerta que deja de cumplirse antes de que la decidas (el estudiante retomó, aprobó…) se cierra sola. Una alerta descartada o con correo enviado no vuelve durante 7 días aunque siga vigente. **Historial** muestra todo lo decidido: qué, cuándo, quién y la nota.

### 8.3 Límite de correos

Cada estudiante recibe como máximo **un correo de refuerzo cada 24 horas y dos por semana**, sumando la bandeja y el botón **🔔 Recordatorio**. Si se pasa del límite, la alerta sigue pendiente y se te dice por qué. Así nadie recibe correos en exceso.

### 8.4 Editar los textos de los correos

En la bandeja, **✏️ Plantillas de correo** abre el texto de cada tipo de alerta. Puedes cambiar el asunto y el cuerpo, e insertar variables con un clic, por ejemplo `{{nombre}}`, `{{avance}}` o `{{fecha_cierre}}`. Usa la vista previa antes de guardar. **↺ Restaurar el texto original** deshace tus cambios.

La alerta «Sin activar» no tiene plantilla: su correo reenvía la invitación con un enlace de activación nuevo.

---

## 9. Reportes de problemas

Los estudiantes reportan problemas con **🛟 Reportar un problema**, desde el paso donde les ocurre (un video que no carga, un minijuego que falla, un problema con el examen o la cuenta).

1. Abre **📨 Casos reportados**. El botón muestra cuántos hay abiertos.
2. Cada caso trae al estudiante (con enlace a su ficha), el paso, su descripción y datos técnicos (navegador, tamaño de pantalla).
3. Para cerrarlo, marca **resuelto** o **rechazado** y escribe la respuesta, que es obligatoria. La respuesta le llega al estudiante por correo y queda en la bitácora.

Si el problema le hizo perder una partida o un intento del examen, compénsalo con lo que explica la sección 10.

Si el reporte trae una corrección de datos personales (nombre, documento), corrígelos en **⚙️ Gestionar** (sección 6) y responde el caso.

---

## 10. Reabrir un paso o conceder un intento del examen

Se usa cuando una revisión individual lo justifica, por ejemplo una falla técnica que el estudiante reportó. **La decisión siempre lleva motivo**: queda en la bitácora y se le envía al estudiante por correo.

Desde la ficha del estudiante (sección 7.2):

| Paso | Botón | Qué hace |
| :--- | :--- | :--- |
| Video | **↺ Reabrir** | Debe volver a verlo. |
| Minijuego | **↺ Reabrir** | Sus partidas se **anulan** (siguen visibles, tachadas, como evidencia), se descuentan los puntos que dieron y vuelve a tener la partida con puntos de esa fase. Es la única forma de repetirla con puntos. |
| Examen | **＋ Conceder un intento extra** | Suma un intento a los 3 del reglamento. |

Los pasos posteriores que ya había completado siguen completados. No se puede reabrir un video que no empezó, un minijuego sin partidas ni el examen de quien ya aprobó.

---

## 11. Práctica presencial en el simulador de realidad virtual

La práctica se hace **en persona**, con el visor de realidad virtual y un auditor. La plataforma no la califica: tú registras el resultado. **Sin una práctica aprobada el estudiante no recibe su constancia**, aunque haya aprobado el examen.

1. Abre la ficha del estudiante, sección **Práctica presencial (simulador VR)**.
2. Pulsa **＋ Registrar resultado de la práctica**.
3. Indica el resultado (aprobada o no aprobada), la fecha (no puede ser futura), el nombre del auditor y, si quieres, observaciones.

El estudiante recibe un aviso. Si no aprobó, ve las observaciones y puede repetirla: registra el nuevo resultado y el último es el que cuenta.

El **📬 Resumen diario** te recuerda quién aprobó el examen y espera el registro de su práctica.

---

## 12. Examen por videollamada

El reconocimiento facial del examen es **opcional**: la ley no permite exigir un dato biométrico. Quien no lo autoriza presenta el examen por **videollamada con un auditor**, que se programa en un plazo máximo de **20 días hábiles** desde su solicitud. La pide al registrarse, escribiendo a SKILLSUP o retirando su autorización desde «Mi progreso». Si no puede asistir en la fecha acordada, queda para la siguiente que programes.

Si la solicitud llega por correo y el estudiante ya tiene registro facial, pídele que use **Retirar mi autorización** en «Mi progreso», o hazlo tú con **🗑️ Eliminar dato biométrico** (sección 17).

En la ficha del estudiante, sección **Examen por videollamada**, ves la fecha de la solicitud y el plazo (en rojo si venció).

1. **Programar:** pulsa **📅 Programar videollamada**, elige fecha y hora y escribe el nombre del auditor. El estudiante recibe un aviso. Para reprogramar, programa otra: reemplaza la pendiente.
2. **El día de la llamada:** con el estudiante en la videollamada, pulsa **▶ Abrir el examen ahora**. El examen queda abierto 2 horas. La supervisión la hace el auditor; la cámara de la plataforma no se usa.
3. Si necesita otro intento, programa otra videollamada.

La alerta **📹 Videollamada por programar** avisa desde 7 días antes de que venza el plazo.

---

## 13. Constancias, estándar IES, acta y cierre de la promoción

### 13.1 Estándar IES de un estudiante

En la tabla de auditoría, **🔍 Ver Estándar IES** revisa los 6 requisitos del estándar institucional y dice si el estudiante **CUMPLE** o qué le falta:

1. Identificación (documento y registro en el curso).
2. Los 30 pasos completados.
3. Nota del examen de 90 % o más.
4. No más de 3 intentos, más los que tú concediste.
5. Como máximo 5 incidencias de supervisión.
6. Constancia emitida con su código.

### 13.2 Constancia

Cuando un estudiante aprueba el examen y tiene la práctica aprobada, puede descargar su constancia en PDF con un código QR. Tú también la descargas desde la tabla. Cualquiera puede verificarla en la página pública **/verificar** con el código o el QR.

### 13.3 CSV de auditoría y acta de la promoción

- **📊 Exportar Auditoría (CSV):** una hoja de Excel con los estudiantes del filtro actual: datos, pasos, nota, intentos, incidentes, práctica, si cumple el estándar y el código de la constancia.
- **📑 Acta Colectiva IES (PDF):** el acta formal de la promoción seleccionada, con el resumen, la tabla de estudiantes, un QR y espacios para las firmas.

Los estudiantes de prueba no aparecen en ninguno de los dos.

### 13.4 Cerrar y sellar una promoción

Cuando la promoción termina y los resultados son definitivos:

1. Selecciona la promoción en los filtros.
2. Pulsa **🔒 Cerrar y Sellar Promoción** y confirma.

La plataforma calcula un **sello criptográfico** con los datos de todos los estudiantes. A partir de ese momento:

- la promoción ya no se edita, no admite matrículas y nadie entra ni sale de ella;
- el panel muestra 🔒 junto a su nombre y el acta imprime el sello;
- el sello se puede verificar después: si alguien alterara los datos, la verificación lo detectaría.

**El cierre no se puede deshacer.** Hazlo solo cuando estés seguro.

---

## 14. Coordinadores y otros administradores

Un coordinador es una persona de la institución que acompaña a **sus** promociones: ve y gestiona solo a esos estudiantes. Úsalo para repartir el trabajo sin dar acceso a todo.

### 14.1 Crear un coordinador

1. Abre **👥 Coordinadores**.
2. En **Nuevo coordinador** escribe su nombre completo y su correo, y marca las promociones que acompaña.
3. Pulsa **Crear y enviar invitación**. Le llega un correo para crear su contraseña. Arriba aparece su enlace por si el correo no llega.

### 14.2 Administrarlos

En la tabla de **👥 Coordinadores**, cada fila tiene:

- **Editar:** cambiar el nombre, el correo o las promociones. El cambio de promociones rige de inmediato.
- **Reenviar activación** o **Restablecer contraseña:** un enlace nuevo.
- **Desactivar** (con motivo) y **Reactivar**. Desactivar cierra sus sesiones al instante.

### 14.3 Qué puede hacer un coordinador

**Puede**, solo con los estudiantes de sus promociones: matricular (uno por uno o con CSV) y editar estudiantes; desactivarlos y enviarles enlaces; ver el seguimiento, la ficha y el análisis por caso; decidir alertas y enviar correos de refuerzo; responder reportes; reabrir pasos y conceder intentos; registrar la práctica presencial; programar y abrir el examen por videollamada; descargar constancias, el acta y el CSV; ver el curso en modo revisión.

**No puede:** crear, editar, cerrar ni sellar promociones; matricular en otras promociones ni mover estudiantes a ellas; usar estudiantes de prueba; editar las plantillas de correo; ver la bitácora general de acciones o de correos, el resumen diario o la preparación del lanzamiento; gestionar coordinadores ni administradores.

En su panel, debajo del título, el coordinador ve de qué promociones está a cargo, y en la esquina dice **Rol Coordinador**. Un coordinador sin promociones asignadas no ve a ningún estudiante.

### 14.4 Otros administradores

Un administrador tiene el panel completo, igual que tú. Crea una cuenta solo para quien vaya a administrar el curso; para el personal de una institución usa coordinadores.

1. Abre **🛡️ Administradores**.
2. En **Nuevo administrador** escribe su nombre completo y su correo.
3. Escribe **tu contraseña** para confirmar. Es una protección: si alguien encuentra tu sesión abierta, no puede darse acceso a sí mismo.
4. Pulsa **Crear y enviar invitación**. Le llega un correo para crear su contraseña; arriba aparece su enlace por si el correo no llega. **Ese enlace solo debe verlo esa persona:** quien lo abra controla la cuenta.

En la tabla, tu cuenta aparece con **(tú)**. Para las demás tienes **Editar**, **Reenviar activación** o **Restablecer contraseña**, y **Desactivar** (con motivo) o **Reactivar**.

**No puedes desactivar tu propia cuenta.** Así nunca queda la plataforma sin un administrador activo. Si te vas, pide a otro administrador que te desactive después de entregarle el panel.

**Para entregar la administración si dejas el proyecto:**

1. Crea la cuenta de la persona que te reemplaza y espera a que la active (en la tabla pasa a **Activa**).
2. Pídele que entre y revise el panel contigo, con este manual.
3. Pídele que desactive tu cuenta, con el motivo «Entrega de la administración».

---

## 15. Ver el curso como estudiante y estudiantes de prueba

### 15.1 Modo revisión

**👁️ Ver el curso (revisión)** te deja recorrer el curso como lo ve un estudiante, para reproducir lo que te reportan:

- todos los pasos están abiertos, sin orden;
- puedes ver los videos y jugar los minijuegos;
- **nada se registra** como avance ni suma puntos;
- el examen no se puede presentar en este modo.

Para volver, usa **← Volver al panel**.

### 15.2 Estudiantes de prueba

Para probar el examen de punta a punta, o reproducir el estado exacto de un estudiante, usa un **estudiante de prueba**: una cuenta normal marcada con **🧪 Estudiante de prueba** al matricularla (o después, en **⚙️ Gestionar**). Usa un correo tuyo para poder activarla.

- No cuenta en los indicadores, el seguimiento, el acta, el CSV, el sello ni el resumen diario.
- Su constancia dice «CERTIFICADO DE PRUEBA — SIN VALIDEZ» y no se verifica.
- En **⚙️ Gestionar** tiene **Herramientas de prueba**: **↺ Reiniciar** (como recién matriculado), **⤳ Llevar a este paso** (eliges un paso y marca como completo todo lo anterior) y **⎘ Copiar su estado** (copia el avance de otro estudiante, sin tocar al original).

**Nunca marques como de prueba a un estudiante real:** dejaría de contar y su constancia perdería validez.

---

## 16. Bitácoras, resumen diario y preparación del lanzamiento

- **🧾 Bitácora de Acciones:** cada cambio hecho por un administrador o un coordinador, con quién, cuándo, sobre quién, el motivo y el antes y el después. Nunca guarda contraseñas ni enlaces.
- **✉️ Bitácora de Correos:** cada correo y su estado: **enviado**, **en cola**, **fallido** o **simulado**. Un correo fallido se puede **Reintentar**. «Simulado» significa que el servidor no tiene configurado el envío real de correos: no salió (sección 19).
- **📬 Resumen diario:** cada mañana llega a los administradores un correo con lo urgente del día: videollamadas de hoy, plazos vencidos, alertas pendientes, reportes abiertos, prácticas por registrar y correos fallidos. El botón muestra cómo saldría hoy y a quién llega. Los días sin pendientes no se envía.
- **🚀 Preparación del lanzamiento:** la tarjeta revisa cinco cosas: los 15 videos, los 15 minijuegos, el banco de 50 preguntas, los documentos legales y la configuración del servidor. **Ver pendientes** dice qué falta.

---

## 17. Datos personales

- **Autorización:** al registrarse, cada estudiante acepta los términos y la política de datos. Si se publica una versión nueva de esos textos, se le pide aceptarla en su próximo ingreso. La ficha muestra su historial de aceptaciones.
- **Manual interno de datos:** antes de usar el panel, lee el [manual interno de protección de datos](legal/MANUAL_INTERNO_DATOS.md): plazos para responder solicitudes, qué hacer ante un incidente y el compromiso de confidencialidad.
- **Retiro por el propio estudiante:** en «Mi progreso» tiene el botón **Retirar mi autorización**. Se borra su registro facial, su examen pasa a videollamada y la acción queda en la bitácora; te aparecerá en **📹 Videollamada por programar**.
- **Revocar el dato biométrico:** si un estudiante retira su autorización del reconocimiento facial, en su ficha, sección «Autorización de datos», pulsa **🗑️ Eliminar dato biométrico** y escribe el motivo. Se borra su registro facial y vuelve al registro, donde puede elegir la videollamada. No se puede hacer con un intento del examen en curso.
- **Conservación automática:** la plataforma borra o anonimiza datos sola, según los plazos de la política: el registro facial a los 30 días de aprobar o del cierre de la promoción; la actividad del curso a los 2 años del cierre; el registro de la constancia a los 10 años; las cuentas de administradores y coordinadores desactivadas, a los 2 años (se anonimizan nombre y correo). No tienes que hacer nada.
- **Corrección de datos:** si un estudiante pide corregir sus datos, hazlo en **⚙️ Gestionar** con el motivo (sección 6).

Los textos legales y los datos del responsable del tratamiento se cambian en el servidor (§11).

---

## 18. Rutina recomendada

**Cada día:**

1. Lee el correo del **resumen diario**.
2. Revisa **📨 Casos reportados** y responde los abiertos.
3. Revisa la pestaña **🔔 Alertas** y decide las pendientes.
4. Si hay videollamadas hoy, ten a mano la ficha del estudiante para **▶ Abrir el examen ahora**.

**Cada semana:**

1. Mira el **📈 Seguimiento del avance** de cada promoción abierta, con **Solo con alertas**.
2. Registra las **prácticas presenciales** que se hicieron.
3. Revisa la **✉️ Bitácora de Correos** por si hay fallidos.

**Al iniciar una promoción:** créala con sus fechas, matricula a los estudiantes, asigna su coordinador y revisa días después la alerta **🔑 Sin activar**.

**Al cerrar una promoción:** registra las prácticas pendientes, revisa el estándar IES, descarga el acta y el CSV, y cuando todo sea definitivo, **ciérrala y séllala**.

---

## 19. Problemas frecuentes

| Problema | Qué hacer |
| :--- | :--- |
| Al estudiante no le llegó el correo de bienvenida | Pídele que revise el correo no deseado. Si no está, en **⚙️ Gestionar** pulsa **🔗 Enviar nuevo enlace de activación** y, si hace falta, cópiale el enlace por otro medio. Revisa el estado en la **✉️ Bitácora de Correos**. |
| Ningún correo sale y la bitácora dice «simulado» | El servidor no tiene configurado el envío de correos (SMTP). Lo configura la persona técnica (§10.5). Mientras tanto, usa **Copiar enlace**. |
| El enlace de activación «venció» o «ya se usó» | Envía uno nuevo desde **⚙️ Gestionar**. |
| El estudiante ve «Demasiados intentos de inicio de sesión» o «Ya te enviamos varios enlaces» | Es una protección: se equivocó de contraseña 10 veces o pidió más de 3 enlaces en 15 minutos. Que espere 15 minutos, o envíale tú un enlace desde **⚙️ Gestionar**. Un grupo completo puede entrar a la vez desde la misma red del hospital sin bloquearse. |
| El estudiante no puede entrar y la plataforma le dice desde cuándo tendrá acceso | Su promoción (o su fecha individual) aún no empieza. Cambia la fecha si corresponde. |
| El estudiante entra pero no puede avanzar | Su promoción ya cerró: está en modo consulta. Si debe seguir, amplía la fecha de cierre (si la promoción no está sellada). |
| Un minijuego se cerró por una falla técnica y perdió su partida | Pide que lo reporte (o hazlo constar en la bitácora) y usa **↺ Reabrir** en ese minijuego. |
| Agotó los 3 intentos del examen por un problema técnico | Revisa su reporte y, si se justifica, **＋ Conceder un intento extra**. |
| Aprobó el examen pero no puede descargar su constancia | Falta registrar su **práctica presencial aprobada** (sección 11). |
| Necesito saber quién cambió algo | **🧾 Bitácora de Acciones** o el historial en **⚙️ Gestionar**. |
| Quien me reemplaza no recibió el correo de su cuenta de administrador | En **🛡️ Administradores** pulsa **Reenviar activación** y, si hace falta, dale el enlace en persona o por un medio privado. |
| Un coordinador no ve a un estudiante | El estudiante está en una promoción que no le asignaste. Edítalo en **👥 Coordinadores**. |
| Matriculé a alguien en la promoción equivocada | **⚙️ Gestionar** → cambia la promoción, con el motivo. |

---

## 20. Lo que no se hace desde el panel

Estas tareas las hace una persona técnica con acceso al servidor. Están descritas en [`DOCUMENTATION.md`](../DOCUMENTATION.md):

- Instalar y actualizar el servidor, el dominio y los certificados (§12). El montaje de un servidor nuevo sigue [`GUIA_DE_MONTAJE.md`](GUIA_DE_MONTAJE.md). Para cada actualización importante sigue la lista **«El día del despliegue»** de [`GUIA_DEL_SERVIDOR.md`](../GUIA_DEL_SERVIDOR.md) (sección 6): te pedirá elegir con ella una ventana sin exámenes y avisar a las instituciones.
- Configurar el envío de correos (SMTP) y el resumen diario (§10.5, §10.19).
- Crear la primera cuenta de administrador, al instalar (sección 2 de este manual). Las demás se crean desde el panel.
- Cargar el banco oficial de preguntas del examen con `npm run seed:questions`. Hay que hacerlo en cada base de datos cada vez que cambian las preguntas.
- Publicar videos y minijuegos nuevos (§«Cómo incorporar el siguiente módulo»).
- Cambiar los textos legales y los datos del responsable del tratamiento (§11).
- Copias de seguridad y restauración de la base de datos (§12).

Si dejas el proyecto: créale a quien te reemplace su cuenta en **🛡️ Administradores** (sección 14.4), entrégale el contacto de la persona técnica y este manual, y pídele que desactive tu cuenta cuando ya tenga el panel.
