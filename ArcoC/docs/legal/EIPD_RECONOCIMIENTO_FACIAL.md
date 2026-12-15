# Evaluación de impacto en protección de datos: reconocimiento facial del examen

**Borrador para revisión del abogado y aprobación de SKILLSUP S.A.S.** · Versión 0.1 · 2026-12-15

| | |
| :--- | :--- |
| Responsable del tratamiento | SKILLSUP S.A.S. (datos de identificación en la Política de tratamiento de datos) |
| Tratamiento evaluado | Verificación de identidad por reconocimiento facial durante el examen final de C-Arm Master |
| Elaboró | [pendiente: nombre y cargo] |
| Revisó (jurídico) | [pendiente] |
| Aprobó | [pendiente: representante legal] |
| Próxima revisión | Antes del lanzamiento, cada año, y siempre que cambie el modelo, el umbral, el proveedor de hospedaje o la finalidad |

> Esta evaluación sigue la Circular Externa 002 de 2024 de la Superintendencia de Industria y Comercio (tratamiento de datos personales en sistemas de inteligencia artificial), que pide evaluar el impacto antes de usar sistemas de IA que traten datos personales, y el principio de responsabilidad demostrada (Decreto 1377 de 2013, art. 26). Los datos técnicos salen del código de la plataforma al 2026-12-15; los archivos se citan para que se puedan comprobar. **No es asesoría jurídica.**

---

## 1. Descripción del tratamiento

### 1.1 Finalidad
Comprobar que quien presenta el examen final es la persona matriculada, para que la constancia de aprobación sea confiable para la institución que contrató el curso. Es la **única** finalidad: el vector no se usa para iniciar sesión, para el resto del curso, para análisis ni para entrenar modelos.

### 1.2 Titulares
Estudiantes del curso: personal de salud mayor de edad (tecnólogos en radiología, instrumentadores, enfermeros, médicos) matriculado por su institución. No hay menores de edad (los términos lo excluyen).

### 1.3 Datos
| Dato | Naturaleza | Dónde vive |
| :--- | :--- | :--- |
| Vector facial de referencia: 128 números que describen el rostro | **Dato sensible** (biométrico, Ley 1581 de 2012, art. 5) | `students.face_descriptor`, cifrado con AES-256-GCM (`server/utils/crypto.js`), clave `BIOMETRIC_ENCRYPTION_KEY` fuera de la base de datos |
| Vector en vivo de cada comprobación | Dato sensible, efímero | Solo en la memoria del servidor mientras se compara; **no se guarda** (`server/services/proctoring.js`) |
| Resultado de cada comprobación (hay rostro / coincide) | Dato personal | En la sesión del examen y en `exam_attempts.proctoring_*` (marcas de tiempo de los latidos) |
| Eventos de supervisión (aviso, suspensión y su motivo) | Dato personal | `exam_logs`, se conservan `EXAM_LOG_RETENTION_DAYS` (se recomiendan 365) |

**No se guardan fotos ni videos.** La imagen de la cámara se procesa en el navegador del estudiante y nunca sale de su equipo; no se captura audio.

### 1.4 Cómo funciona
1. **Registro (una vez):** en el primer ingreso, el estudiante lee la autorización biométrica y elige: verificación facial o examen por videollamada. Si elige la facial, el navegador detecta su rostro con modelos de `@vladmandic/face-api` (TinyFaceDetector, 68 puntos de referencia y red de reconocimiento), servidos desde el propio servidor (`/models`), calcula el vector y lo envía. El servidor lo cifra y lo guarda.
2. **Examen (30 minutos máximo):** cada 3 segundos el navegador detecta el rostro en el cuadro actual y envía al servidor si hay un rostro y su vector. El servidor descifra el vector de referencia y calcula la distancia euclidiana: coincide si es menor que **0,6** (`FACE_MATCH_MAX_DISTANCE`). El navegador ya no recibe el vector registrado ni decide si coincide.
3. **Reglas automáticas** (`server/services/proctoringSocket.js`):
   * 15 s sin señal: aviso en pantalla;
   * 30 s sin señal: el intento se suspende;
   * 3 revisiones seguidas (cada 10 s) sin rostro o con otra identidad: el intento se suspende;
   * un intento sin latidos continuos (huecos de más de 60 s) no se califica;
   * se rechazan las cámaras virtuales conocidas (OBS, Snap, EpocCam y similares).
4. **Revisión humana:** toda suspensión queda en la ficha del estudiante. El estudiante puede reportarla desde la plataforma; un administrador o su coordinador la revisa en máximo 5 días hábiles y puede conceder otro intento (términos de uso, debido proceso).
5. **Eliminación:** el vector se borra solo 30 días después de aprobar el examen o del cierre de la promoción, lo primero que ocurra (`server/services/retention.js`), o en cuanto el estudiante retira la autorización desde «Mi progreso» o un administrador la revoca a su pedido.

### 1.5 Quién interviene
| Quién | Qué ve |
| :--- | :--- |
| SKILLSUP (administradores) | Si el estudiante tiene vector registrado (sí/no), los eventos y suspensiones. **No ven el vector** |
| Coordinadores de la institución | Lo mismo, solo de sus promociones |
| Institución contratante | El resultado del examen y la constancia. **Nunca recibe el vector** |
| Proveedor de hospedaje (encargado) | Aloja la base cifrada; no tiene la clave en la base. [pendiente: proveedor y país] |
| Terceros (analítica, publicidad, proveedores de IA) | **Ninguno.** No hay scripts de terceros en el navegador y el reconocimiento no usa servicios externos |

---

## 2. Necesidad y proporcionalidad

### 2.1 ¿Es necesario?
El examen se presenta en línea, sin presencia física. Sin alguna forma de supervisión, cualquiera podría presentarlo por otra persona y la constancia perdería valor para la institución. Hay que verificar la identidad; la pregunta es cómo.

### 2.2 Alternativas consideradas
| Alternativa | Por qué no se eligió como única opción |
| :--- | :--- |
| Sin supervisión | La constancia no sería confiable |
| Grabar video del examen | Más invasivo: imagen completa, entorno del hogar, conservación de grabaciones |
| Supervisión humana en vivo para todos | No escala a promociones grandes; sí se ofrece como alternativa |
| Examen presencial | Contradice el modelo virtual; la parte presencial ya es la práctica en simulador |
| **Vector facial calculado en el navegador, sin fotos, con alternativa por videollamada** | **Elegida:** la menos invasiva que permite verificar a escala |

### 2.3 Minimización
* Solo un vector de 128 números; ni fotos, ni video, ni audio.
* El vector en vivo no se guarda.
* Solo durante el examen; el resto del curso no usa la cámara.
* Se borra a los 30 días de aprobar o del cierre de la promoción.

### 2.4 Libertad de la autorización
La biometría **no es condición** para tomar el curso ni para presentar el examen (Decreto 1377 de 2013, art. 6). Quien no la autoriza presenta el examen por videollamada con un auditor, que un administrador programa en un plazo máximo de **20 días hábiles** desde la solicitud (decisión de SKILLSUP del 2026-12-15). Si la persona no puede asistir ese día, queda para la siguiente programación. La autorización se puede retirar en cualquier momento desde «Mi progreso», con un botón y sin costo, y el examen pasa a videollamada.

La SIC ha sancionado exigir reconocimiento facial sin una alternativa real (caso Mercado Libre, 2025) y ha dicho que la biometría requiere autorización previa, expresa e informada y una opción para quien no la quiera (Resolución 52185 de 2025). Esta alternativa debe ser **equivalente en la práctica**: ver el riesgo R6.

---

## 3. Riesgos

Escala: probabilidad e impacto de 1 (bajo) a 3 (alto); nivel = probabilidad × impacto. El riesgo **residual** es el que queda con las medidas actuales.

| ID | Riesgo para el titular | Prob. | Imp. | Medidas actuales | Residual |
| :--- | :--- | :---: | :---: | :--- | :---: |
| R1 | **Falso rechazo:** el sistema no reconoce a la persona correcta (iluminación, gafas, barba, cámara de baja calidad) y suspende su intento | 2 | 2 | Aviso previo; 3 revisiones seguidas antes de suspender; revisión humana en 5 días hábiles; intento adicional; modalidad por videollamada | **Medio (4)** |
| R2 | **Sesgo demográfico:** el modelo falla más con ciertos tonos de piel, edades o rasgos | 2 | 3 | Revisión humana de toda suspensión; alternativa por videollamada. **Falta medir** la tasa de falsos rechazos por grupo | **Medio-alto (6)** → ver M2 |
| R3 | **Suplantación:** otra persona presenta el examen con una foto o un video del estudiante | 2 | 2 | Comparación en el servidor; rechazo de cámaras virtuales conocidas. **No hay prueba de vida** | **Medio (4)** → ver M3 |
| R4 | **Filtración del vector** por acceso indebido a la base | 1 | 3 | Cifrado AES-256-GCM con clave fuera de la base; respaldos cifrados obligatorios; acceso por roles; nadie ve el vector en el panel; borrado a los 30 días | **Bajo (3)** |
| R5 | **Uso para otra finalidad** (identificar en otros contextos, vender, entrenar modelos) | 1 | 3 | La política fija una sola finalidad; el código solo compara; no hay terceros | **Bajo (3)** |
| R6 | **Alternativa no equivalente:** la videollamada tarda o no hay auditores, y quien no autoriza queda en desventaja | 2 | 2 | Plazo de 20 días hábiles; alerta en el panel y en el resumen diario desde 7 días antes del vencimiento | **Medio (4)** → ver M4 |
| R7 | **Decisión automatizada sin explicación:** el estudiante no entiende por qué se suspendió | 2 | 2 | El motivo queda registrado y se muestra; reporte desde la plataforma; revisión humana | **Bajo-medio (3)** |
| R8 | **Conservación excesiva** | 1 | 2 | Borrado automático diario y probado (suite E2E 51) | **Bajo (2)** |
| R9 | **Pérdida de la clave de cifrado:** se pierden los vectores | 1 | 1 | Guía del servidor: clave guardada fuera del servidor; el estudiante solo vuelve a registrar su rostro | **Bajo (1)** |
| R10 | **Presión indebida:** el estudiante siente que no puede negarse porque lo matriculó su empleador | 2 | 2 | Texto claro de «no estás obligado(a)»; la institución nunca ve el vector ni sabe la modalidad salvo por el panel. Ver M5 | **Medio (4)** |

---

## 4. Medidas adicionales propuestas

| ID | Medida | Reduce | Responsable | Estado |
| :--- | :--- | :--- | :--- | :--- |
| M1 | Probar el flujo en equipos y cámaras reales de los estudiantes (computadores de hospital, portátiles, tabletas) antes del lanzamiento | R1 | SKILLSUP | ⏳ Pendiente (prueba en dispositivos reales) |
| M2 | Medir durante el primer año la tasa de suspensiones por «identidad no coincide» que la revisión humana anula, y revisar el umbral de 0,6 si supera un límite acordado (por ejemplo, 2 % de los intentos) | R1, R2 | SKILLSUP | ⏳ Por definir el límite |
| M3 | Evaluar una prueba de vida sencilla (parpadeo o giro de cabeza) si aparecen casos de suplantación; mientras tanto, revisar cualquier patrón raro en los registros | R3 | SKILLSUP / desarrollo | ⏳ Evaluar |
| M4 | Asignar auditores suficientes para cumplir los 20 días hábiles y que la promoción no cierre antes para quien espera su videollamada | R6 | SKILLSUP | ⏳ Procedimiento interno |
| M5 | Pedir en el contrato con cada institución que no presione a su personal para elegir una modalidad ni pregunte por ella | R10 | Abogado | ⏳ Contrato |
| M6 | Registrar el tratamiento en el manual interno de datos y capacitar a quien atienda las solicitudes | R4, R7 | SKILLSUP | ✅ Borrador en `MANUAL_INTERNO_DATOS.md` |
| M7 | Repetir esta evaluación si cambia el modelo, el umbral, el proveedor de hospedaje o la finalidad | Todos | SKILLSUP | Permanente |

---

## 5. Conclusión (para aprobar o corregir)

Con las medidas actuales el tratamiento es **necesario y proporcionado** para la finalidad: usa el mínimo de datos, no guarda imágenes, compara en el servidor con el vector cifrado, borra el dato a los 30 días, ofrece una alternativa sin biometría y toda decisión automática tiene revisión humana. Los riesgos residuales más altos son el **sesgo del modelo (R2)** y la **equivalencia de la alternativa (R6)**; se recomienda no lanzar sin M1 y M4, y medir M2 desde la primera promoción.

**Decisión:** ☐ Se aprueba · ☐ Se aprueba con las medidas M__ · ☐ No se aprueba

Firma: __________________ Fecha: __________

---

## Anexo: referencias
* Ley 1581 de 2012 (arts. 5, 6 y 17) y Decreto 1377 de 2013 (arts. 6, 9 y 26), compilado en el Decreto 1074 de 2015.
* Superintendencia de Industria y Comercio, Circular Externa 002 de 2024, lineamientos sobre el tratamiento de datos personales en sistemas de inteligencia artificial.
* SIC, sanción a Mercado Libre (2025) y Resolución 52185 de 2025 sobre datos biométricos.
* Plataforma: `server/services/proctoring.js`, `server/services/proctoringSocket.js`, `server/utils/crypto.js`, `server/services/retention.js`, `server/config/legalDocuments.js`, `client/src/hooks/useProctoring.js`; auditoría legal en [`../AUDITORIA_LEGAL.md`](../AUDITORIA_LEGAL.md) (L-01, L-22 a L-24).
