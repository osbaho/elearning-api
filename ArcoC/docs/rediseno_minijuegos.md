# Rediseño de los minijuegos del simulador Arco en C

**Fecha:** 2026-12-02 · **Auditado:** 2026-12-10 (sección 9) · **F6 terminada:** 2026-12-10 (sección 9.5) · **Segunda auditoría:** 2026-12-11 (sección 10) · **Etapa F7 preparada:** 2026-12-12 (sección 11)
**Estado:** los 15 pasos se juegan en la escena única `Simulador` y el legado 3D se borró (F0–F5). La auditoría del 2026-12-10 encontró que los 9 juegos de lectura de imagen (F4) habían vuelto al formato de formulario; **la etapa F6 los rehízo** con las reglas verificables del pilar 4 y cerró los pendientes de F5 (sección 9.5). La auditoría del 2026-12-11 comparó el resultado con los dos documentos de origen, corrigió los defectos de interfaz y de juego que quedaban y retiró lo que no cumplía ninguna función (sección 10). Quedan las decisiones de diseño de la sección 10.5, que la etapa F7 ordena (sección 11), la medición en teléfonos reales y la revisión clínica: los bancos siguen con `reviewStatus: pendiente_revision_clinica`.
**Antecedente:** [auditoria_game_feel_minijuegos.md](auditoria_game_feel_minijuegos.md)
**Fuentes del curso revisadas:** guiones `docs/guiones/guion_modulo_[1-5].md`, lecturas `client/public/documents/lectura_parte[1-5].pdf`, `guia_rapida_bolsillo.pdf` y fotogramas de los videos de los módulos 1 a 4.

---

## 0. Decisión de fondo: empezar limpio

**Qué se hizo:** se construyó el simulador de nuevo en el mismo proyecto Unity, con una sola escena 2D, y se migró paso por paso. Los minijuegos antiguos funcionaron hasta que cada paso tuvo su versión nueva; luego se borraron (F5). El repositorio guarda la versión anterior en su historial (antes de `04060e0`).

**Por qué un inicio limpio y no una corrección:**

1. **El problema está en la base, no en los detalles.**
   - 12 de los 15 juegos son formularios.
   - Las 5 escenas 3D no responden a las decisiones del estudiante.
   - El código de interfaz (`CArmUIController`, 2.255 líneas; `CArmSceneSetupWizard`, 1.881; `ModuleSceneHudController` y 4 binders) mezcla diseño, lógica y textos.
   - Corregirlo costaría más que rehacerlo.
2. **El 3D no aporta aprendizaje y sí cuesta.**
   - El oficio se aprende leyendo **la imagen fluoroscópica** y ubicando **personas y equipo en la sala**. Ambas cosas son 2D: un monitor y un plano visto desde arriba.
   - La escena 3D actual pesa en memoria (96–115 MB de WASM) y en celulares emulados cae a 28–39 fps.
   - Un simulador 2D carga más rápido, corre fluido en teléfonos y se parece a las infografías de los videos (diagramas limpios y tarjetas cian).
3. **Reversible:** se conserva todo lo antiguo hasta que la versión nueva de cada paso esté probada.

**Qué se reutilizó** (rutas actuales, bajo `Simulador_ArcoEnC_M01/Assets/`):

| Pieza | Dónde quedó y para qué |
|---|---|
| `Plataforma/Web/WebLaunchContext`, `Plataforma/Web/CaseSession`, `Plataforma/Web/PuentePlataforma` (antes `Plataforma/Scorm/ScormBridge`) | Contrato con la plataforma: intento, paso, casos sorteados, `phase-result` con `score`, `errors`, `doseMsv` y `timeSeconds`, y `phase-ack`. **El contrato no cambió.** |
| `Plataforma/Comun/Log`, `Plataforma/Comun/ErrorEntry` | Registro y detalle de errores por caso. |
| Reglas de `MinigameBase` (puntaje con deuda, errores, tutor al tercer error, tiempo congelado) | Reescritas en C# puro y con pruebas: `Simulador/Logica/SesionDeJuego` y `ReglasDePuntaje`. `MinigameBase` se borró. |
| Modelos de `Domain/` (ánodo, dosis, dosímetro, órdenes) | Reescritos con los números de la sección 2: `Logica/ControlDelHaz`, `FisicaDeDosis`, `Sala`, `Dictado`. Los originales se borraron. |
| `Plataforma/UI/HudJuice` | Cartel de cierre proporcional al resultado. |
| ~~`Plataforma/Audio/AudioSFXManager`~~ | No se reutilizó: el simulador tiene su propio `Kit/AudioSimulador` (síntesis sin assets: pitido de exposición, clics del dosímetro). Se borró el 2026-12-11, junto con el camino SCORM 2004 de `ScormBridge`, que tampoco se usaba. |
| `Plataforma/UI/CyanNeonUiFactory` | Paleta y fábrica TMP. |
| `Plataforma/Editor/ArcoCWebGLBuilder`, plantilla `CArmEmbed`, Brotli y DPR limitado | Build y entrega web. |
| Bancos de casos del servidor (6 por fase, se juegan 3) y la analítica por caso | Se reescribieron **los datos**. El formato y el sorteo no cambiaron. |

**Qué se borró en F5:** las escenas `Modulo01`–`Modulo05`, toda la carpeta `Assets/Legado` (`CArmSceneSetupWizard`, `Modules2To5SceneBuilder`, `CArmUIController`, `ModuleSceneHudController`, los binders, `AnatomicalTargetManager`, los 15 controladores y los modelos 3D) y `WebSceneRouter`. **Quedó un resto:** `Nucleo/Cascaron.cs` todavía intenta abrir la escena antigua si un paso no está en `RegistroDeJuegos` (`EscenasAntiguas`, `AbrirEscenaAntigua`). Hoy no pasa porque los 15 están registrados, pero si pasara se cargaría una escena que ya no existe. Ver 9.3.

---

## 1. Pilares de diseño (los criterios con que se juzga cada minijuego)

1. **Un verbo por pantalla.** Arrastrar, sostener, señalar o dictar. Nada de formularios con diez controles.
2. **El monitor manda.** Cuando la lección es una imagen, la retroalimentación **es** la imagen: el estudiante lee el doble contorno, el ruido, la saturación o el tornillo que sobresale. No hay "Meta ±3°".
3. **La dosis es la moneda.** Cada disparo cuesta dosis visible y audible al paciente y al equipo. El total viaja a la plataforma (`doseMsv`, que ya existe en el contrato). ALARA deja de ser un rótulo y pasa a ser la regla del juego.
4. **Recuperar, no reconocer.** Ningún control muestra el valor correcto. Las metas aparecen **solo** cuando se activa el tutor, al tercer error.
5. **Primero la consecuencia, después la explicación.** El error se ve (la dispersión alcanza al ayudante, la imagen sale lavada, el contador se dispara). Luego la Dra. Nova da una sola línea con el porqué.
6. **Casos que cambian la respuesta.** Cada banco de 6 casos varía el dato que decide: grosor del paciente, lado, equipo, hallazgo. Memorizar la respuesta de un compañero no sirve.
7. **Juice con significado y medido** (Hicks 2019; Kao 2020 y 2024). Los efectos repiten información clínica y dependen del éxito. Nada de confeti por tocar un botón. Debe haber una opción para reducir el movimiento.
8. **Sesión corta.** De 3 a 5 minutos por partida, mínimo 30 s (regla de la plataforma) y objetivos táctiles de al menos 44 px.

### Cómo se comprueba el pilar 4 (agregado tras la auditoría)

La auditoría encontró que "recuperar, no reconocer" se rompía por detalles de interfaz, no por la lógica. Estas reglas lo vuelven verificable:

- **Botones que describen el gesto, no el veredicto.** "Rotar pierna +4°" sí; "Cadera: reparos" o "Retirar de servicio (fisurado)" no, porque nombran la respuesta.
- **Opciones con el mismo peso.** En una elección, ninguna opción trae una cifra o un motivo que la delate ("Aceptar guía (TAD < 25 mm)" la delata). Si hay dos opciones, ambas tienen que ser plausibles.
- **Las marcas ●/■ dicen el estado, no si está bien.** "● Puesto / ■ No lo llevas" describe lo que se ve. "● Lado detector" solo cuando es lo correcto es un veredicto: no va.
- **El monitor no se rotula con el hallazgo.** El rótulo dice qué proyección es ("LATERAL"), nunca qué muestra ("LATERAL: DESPLAZAMIENTO").
- **La misión dice el objetivo, no la solución.** "Consigue una lateral condilar verdadera" sí; "rodilla con láser y cadera con reparos" no. Las cifras y los rangos van solo en el tutor.
- **No hay "verificar/confirmar" de un toque para algo que la ficha pide hacer** (arrastrar, sostener, tocar en la imagen). Si la ficha dice arrastrar los obstáculos, se arrastran.

### Puntaje (igual para los 15)

- **Por caso resuelto:** 25 puntos.
- **Bono de eficiencia por caso:** 0 a 8 puntos, según los disparos y la dosis comparados con la referencia experta del caso.
- **Error:** −10 puntos.
- **Rango:** de 0 a 100; aprueba con 70 o más.
- **Lo que no da puntos:** tocar un control.
- **Sin errores:** +1 al final (3 casos perfectos = 100).
- La plataforma conserva su regla de 10, 5 o 0 Puntos de Reserva.
- **Balance decidido el 2026-12-02 (punto de control F1):** con 25 por caso, −10 por error y aprobación en 70, **un solo error reprueba la fase salvo que los bonos de eficiencia lo cubran** (3 × 25 − 10 = 65, más hasta 24 de bono). El usuario lo revisó y decidió mantenerlo. En los juegos donde una falsa alarma cuenta como error (Sala Segura) esto pesa más: conviene medirlo con estudiantes reales antes del lanzamiento.

---

## 2. Datos de los guiones y lecturas revisados en internet

El simulador enseña con números. Revisé las cifras que usan los minijuegos. **Lo marcado con ⚠ o ❓ no debe aparecer en el juego tal como está.** Además, conviene revisarlo en los PDF, los guiones y, si se puede, en los videos.

| Afirmación del material | Estado | Lo que usará el simulador | Fuente |
|---|---|---|---|
| El paciente absorbe ~80 %, se dispersa 10–20 % y llega ~2 % al detector (80/20/2) | ✅ Confirmado | Igual | [AO Trauma, *Characteristics of X-rays*](https://int.aofoundation.org/trauma/-/media/project/aocd/aotrauma/documents/competency-based-education/18orphandoutenglishcharacteristicsofxraysnlogo.pdf) |
| La dispersión vuelve sobre todo hacia el lado del tubo; tubo abajo y detector arriba | ✅ | Igual | AO Trauma; [AORN](https://aorn.org/outpatient-surgery/article/2019-April-reduce-the-risk-of-radiation-exposure) |
| Del lado del tubo en lateral, el torso recibe **25 veces** más | ❓ No encontré la fuente del 25x | "Varias veces más" (los estudios reportan entre 2,7 y 10 veces o más según el montaje). La lateral es la proyección de mayor riesgo | [Lee 2012](https://www.qxmd.com/r/22198350); [Spine Surg Relat Res 2023](https://pmc.ncbi.nlm.nih.gov/articles/PMC10447199) |
| El tubo arriba triplica la dosis en ojos y tiroides | ⚠ El orden de magnitud es correcto, la cifra exacta varía | "Mucho mayor" (en un maniquí, unas 5 veces a la altura de los ojos) | [AAPM, Schippers](https://cardiovascularbusiness.com/topics/cardiac-imaging/aapm-c-arm-radiation-scatter-least-head-feet) |
| La dosis directa en las manos es al menos 20 veces la dispersa | ✅ | Igual | Lee et al., *Spine* 2012 |
| Girar la cabeza y usar protector tiroideo reducen la dosis a ojos y tiroides | ✅ Cualitativo | Igual. El "90°" y el "88,9 %" no se pudieron verificar y no se muestran como cifra | Lee 2012 |
| El láser reduce el tiempo de fluoroscopia un 19 % (rodilla 39 %, tobillo 29 %) y no ayuda en cadera | ✅ | Igual. "Paciente con IMC > 40" es un agregado del material | [Shuler et al., *J Orthop Trauma* 2013](https://pure.psu.edu/en/publications/laser-targeting-with-c-arm-fluoroscopy-effect-on-image-acquisitio/) |
| Las órdenes estandarizadas reducen los disparos de 12 a 6 | ✅ (Yeo, Gordon y Nusem; *ANZ J Surg*, **2014**, no 2013) | Igual | [Yeo 2014](https://bvbvf1.bib-bvb.de/vufind/PrimoRecord/cdi_proquest_miscellaneous_1518813560) |
| Código de colores de palancas **universal** (azul orbital, amarillo wig-wag, naranja horizontal, verde vertical) | ⚠ No es universal: depende del fabricante (Siemens usa azul para orbital, por ejemplo) | El juego enseña a **leer la leyenda del equipo que se tiene delante**: cada caso trae un equipo con su propia leyenda | [Siemens Cios Flow](https://academy.siemens-healthineers.com/_/en-us/cios-flow-hardware-overview-online-training); manuales OEC |
| Mini arco en C: **10 veces** más dosis a las manos (Vosbikian 2014) | ⚠ Mal citado. Diez veces es la **salida del equipo por caso, mayor en el mini arco** (mediana 10 frente a 0,7 mGy del arco grande; revisado en el resumen el 2026-12-14). En las manos fue cerca del **doble** (1.000 mrem en 89 casos frente a 380 en 71) | "Cerca del doble en las manos, por usarlo más y más cerca". Ubicarse del lado del detector. En configuración horizontal la mano recibe mucho más | [Vosbikian 2014](https://researchdiscovery.drexel.edu/esploro/outputs/journalArticle/Radiation-exposure-to-hand-surgeons-hands/991021838155204721); [estudio de configuraciones](https://pmc.ncbi.nlm.nih.gov/articles/PMC6917351) |
| "Efecto mesa": no apoyar la mano sobre el detector del mini arco | ⚠ No proviene de Vosbikian. La mano cerca del **detector** (lejos del tubo) es lo que se recomienda | El error real es la mano del **cirujano** en el haz o cerca del tubo | Ídem |
| Los guantes plomados en el haz hacen que el ABC suba la técnica | ✅ | Igual | Wagner y Mulhern, *Radiology* 1996 |
| Pulsado: a 8 pps se recibe el 40 % de la dosis y a 4 pps el 25 % (GE) | ❓ No verificado | "Menos pulsos por segundo, menos dosis" (hasta −72 % en un ensayo), sin porcentajes por marca | [ensayo con OEC 9900](https://thieme-connect.de/products/ejournals/html/10.1055/a-2284-8656); [OIEA](https://www.iaea.org/resources/rpop/health-professionals/interventional-procedures/good-practices-in-interventional-fluoroscopy) |
| Modo Cine = 300 % de la dosis | ❓ | "Multiplica la dosis", sin cifra | — |
| Quitar la rejilla en pediatría reduce la dosis 50–60 % | ⚠ Los estudios reportan entre 20 y 47 % | "Reduce la dosis de forma importante". El criterio es el **tamaño** (< 20 kg o extremidad delgada), no la edad | [AAPM 2021](https://w4.aapm.org/meetings/2021AM/programInfo/programAbs.php?aid=58756); [PMC6937389](https://pmc.ncbi.nlm.nih.gov/articles/PMC6937389) |
| Distancia foco-piel mínima: 30 cm en arco móvil y 20 cm en usos quirúrgicos específicos y mini arco | ✅ (norma de EE. UU. 21 CFR 1020.32, como referencia) | Igual, citado como referencia | [eCFR 1020.32](https://www.ecfr.gov/current/title-21/chapter-I/subchapter-J/part-1020/section-1020.32) |
| Telas DRF de sulfato de bario: −25 a −89 % atrás y −55 a −94 % adelante, sin perder calidad de imagen | ✅ | Además, **la guía del estudio sí recomienda ponerla detrás, en la zona de interés (ROI)**, y adelante solo fuera de ella. El guion dice "no tapar la ROI": se corrige | [Cha 2020](https://pure.korea.ac.kr/en/publications/shielding-effect-of-radiation-dose-reduction-fiber-during-the-use/) |
| Radio distal: "tangencial 11–15°" y "oblicuas 20–30°" | ⚠ No coincide con la técnica descrita | **PA inclinada ~11°** y **lateral inclinada ~22°** para tornillos articulares; **vista tangencial dorsal** para tornillos dorsales (tercer y cuarto compartimento, EPL); **oblicuas a 45°** | [revisión DTV](https://pmc.ncbi.nlm.nih.gov/articles/PMC11556970); [tilt views](https://pmc.ncbi.nlm.nih.gov/articles/PMC4742260) |
| Resolución 1811 de 2025 (Colombia) | ✅ Existe: reglamenta equipos generadores, licencias y servicios de protección radiológica, y reemplaza la 482 de 2018 | Se cita como **norma colombiana de equipos y licencias**. Los **límites de dosis** (20 mSv/año promedio en 5 años, 50 en un año; cristalino 20; feto 1 mSv) se atribuyen a la **ICRP 103/118 y la OIEA GSR Part 3**, salvo que el texto de la 1811 los fije | [MinSalud](https://www.minsalud.gov.co/Normatividad_Nuevo/Resolucion%20No%201811%20de%202025.pdf) |
| Modelo 8-DoF y algoritmo CLIK (Shao 2014) | ✅ Existe, pero es ingeniería robótica | **Fuera del juego**: no cambia ninguna decisión del cirujano | — |

**Por confirmar con el equipo clínico** (son estándares de enseñanza, pero conviene validarlos): entrada del arco a ~45° entre las piernas en la mesa de tracción; TAD < 25 mm (Baumgaertner); mortaja a 15–20° de rotación interna; Grashey a 30–45°; perímetro de 2 m como referencia operativa.

> **Nota sobre los videos y las lecturas.** El video M2 V3 (ya publicado) repite el 25x; corregirlo requiere volver a producirlo. **Las cinco lecturas y la guía de bolsillo se corrigieron el 2026-12-10** con las cifras de esta tabla (fuentes `.md` en `ArcoC/public/documents/`, PDF regenerados). **Los guiones de los videos por producir también se corrigieron el 2026-12-10:** `guion_modulo_5.md` (vistas de radio distal, paradoja del mini arco sin el «10x», giro de cabeza sin «90°», dosis directa en manos ≥ 20 veces la dispersa, excepción del codo que no se puede flexionar) y la especificación de minijuegos de `guion_modulo_4.md` y `guion_modulo_5.md`, que describía los juegos 3D borrados. El video 3 del módulo 4 no tenía cifras por corregir.

---

## 3. El kit común (se construye una vez y lo usan los 15)

**Dónde está cada pieza:** `Simulador/Kit/MonitorFluoroscopico` (K1, con la imagen en `Logica/ImagenFluoroscopica` y `Juegos/MonitorComun`), `PedalDeExposicion` y `Dosimetro` (K2), `SalaVista` (K3, con el modelo en `Logica/Sala`), `DictadoOrdenes` (K4, con `Logica/Dictado`), `TarjetaNova` (K5) y `Cierre` (K6). Desde F6 están también `Kit/Arrastrar` (piezas que se arrastran a zonas y el botón sostenido para gestos como frotar o girar la cabeza) y la opción de **movimiento reducido** del pilar 7: con `prefers-reduced-motion` la plataforma agrega `motion=reduce` a la URL y el simulador apaga partículas, sacudidas, destellos y el parpadeo del pedal.

### K1. Monitor fluoroscópico procedimental

- **Qué es:** una imagen en escala de grises de 256×256 que se dibuja **en el procesador solo al disparar** (no en cada cuadro). Es barata en un teléfono y no necesita shaders.
- **Capas:**
  - **Anatomía:** formas suaves para la cortical y el hueso trabecular. Plantillas: fémur, rodilla con cóndilos, tobillo con mortaja, cadera con cabeza femoral, hombro con glena, radio distal y vértebra con platillos y pedículos.
  - **Implantes:** clavos, tornillos y placas. Son blancos puros y se pueden señalar con un toque.
  - **Física del disparo:**
    - kVp bajo: hueso blanco sin detalle.
    - kVp alto: imagen lavada y gris.
    - mA bajo: ruido cuántico.
    - Metal en el centro: el brillo automático (ABC) se sobreexcita y la imagen satura.
  - **Geometría:**
    - Doble contorno según el error de rotación o de paralelaje.
    - Desplazamiento según el centrado.
    - Distorsión en corsé si el receptor es un intensificador (II).
    - Obturadores de colimación.
  - **Última imagen retenida (LIH):** la imagen queda congelada y se puede trabajar sobre ella sin volver a disparar.
- **Entrada:** el estudiante **toca** sobre la imagen para señalar un hallazgo (tornillo, grieta, borde). El acierto se juzga por distancia al objetivo, con tolerancia.

### K2. Dosis como recurso

- **Pedal sostenido:** mientras está presionado se oye el pitido real de exposición y la dosis sube. Pulsado y continuo suenan distinto.
- **Dosímetro personal en vivo:**
  - Barra por persona con forma y texto, no solo color (accesibilidad).
  - Clics tipo Geiger cuya frecuencia sigue la tasa de dosis: la ley del inverso del cuadrado se **oye**.
- **Presupuesto y referencia:** cada caso trae su referencia experta (disparos y dosis). El cierre compara: "Tus disparos: 7 · Referencia: 3".
- **Envío a la plataforma:** la dosis total va en `doseMsv`.

### K3. Sala vista desde arriba

- **Elementos:** plano del quirófano con la mesa, el paciente, el arco (con tubo y detector orientables) y fichas arrastrables (cirujano, ayudante, instrumentador, circulante, anestesia).
- **Mapa de dispersión:**
  - Modelo simple con la dispersión saliendo del paciente: la intensidad cae con 1/d².
  - Pesa más del lado del tubo.
  - Con el tubo arriba sube a la altura de la cabeza.
  - Se dibujan el círculo de 2 m y la nube de partículas al disparar.
- **Consecuencia visible:** quien quedó mal ubicado "recibe" partículas y su barra salta.

### K4. Dictado de órdenes en bucle cerrado

- **Cómo se arma:** tres columnas (movimiento, dirección anatómica, magnitud en cm o grados) con opciones reales y trampas coloquiales.
- **Qué pasa al dictar:** el arco se mueve **según lo que se dijo**. Una orden vaga ("un pelo hacia mí") lo mueve poco y en una dirección impredecible; esa es la consecuencia.
- **Cierre del bucle:** el tecnólogo repite la orden, como se hace en la práctica.

### K5. Dra. Nova, tutor y consecuencias

- **Tarjeta de consecuencia:** una línea con el porqué, después de que el error ya se vio.
- **Varios errores a la vez:** se muestran juntos, no uno por intento.
- **Tutor al tercer error:** congela el tiempo, muestra **las metas** (el único momento en que aparecen) y guía paso a paso con datos **del caso en juego**, nunca con textos fijos por posición.
- **Voz (fase posterior, no hecha):** líneas clave grabadas con la misma voz de los videos, siempre con subtítulos.

### K6. Cierre de partida

- **Contenido:** resultado por caso, disparos y dosis comparados con la referencia, y los conceptos en los que falló (agrupados por código de error).
- **Celebración:** proporcional (el cartel actual de `HudJuice`), sin confeti si no aprobó.

---

## 4. Los 15 minijuegos

Formato de cada ficha:
- **Video:** el video que lo habilita.
- **Lección:** el objetivo de aprendizaje.
- **Verbo:** la acción principal.
- **Pantalla:** lo que se ve.
- **Casos:** qué cambia entre los 6 casos.
- **Éxito:** cuándo se supera.
- **Errores:** códigos que registra.
- **Juice clínico:** la respuesta con significado.
- **Fuera:** qué se elimina respecto de la versión actual y por qué.

### Módulo 1. Fundamentos

#### M1 MG1 · «Sala Segura» (reemplaza a Protocolo Cero)
- **Estado (2026-12-10):** ✅ Cumple (`Juegos/M1/JuegoSalaSegura`, reglas en `Logica/SalaSegura`). Detalle menor: el panel «Tu equipo» marca ●/■ según lo que llevas puesto; es estado visible, pero la ■ ámbar señala el peligro sin que el estudiante lo busque.
- **Auditoría (2026-12-11):** el equipo del operador ya no pinta en ámbar la prenda que falta: señalaba el peligro antes de buscarlo. Sigue siendo una lista de tres prendas; la silueta que proponía la auditoría de origen no se hizo (sección 10.5).
- **Video:** M1 V1 (S.E.R., ALARA: tiempo, distancia y blindaje; tubo abajo; cultura de seguridad).
- **Lección:** antes del primer disparo, la sala debe estar segura.
- **Verbo:** **señalar los peligros** y corregirlos.
- **Pantalla:** la sala vista desde arriba (K3) más una silueta del operador.
- **Casos:** cada uno esconde entre 3 y 4 peligros de un banco:
  - tubo arriba
  - circulante sin delantal dentro de los 2 m
  - operador sin protector tiroideo o sin dosímetro
  - ayudante pegado al haz
  - pedal en continuo

  Algunos casos traen un peligro que **parece** un error y no lo es: un distractor, para premiar el criterio y no el clic compulsivo.
- **Éxito:** corregir todos los peligros y hacer un disparo sostenido limpio (la nube de dispersión no alcanza a nadie sin protección).
- **Errores:**
  - `SS_HAZARD_MISSED`: disparó con un peligro sin corregir.
  - `SS_FALSE_ALARM`: "corrigió" algo correcto.
  - `SS_SILENT_SHOT`: disparó sin aviso verbal.
- **Juice clínico:** cada peligro corregido muestra la dispersión antes y después; la barra de la persona protegida baja con un sonido grave.
- **Fuera:** el rotulado de las 5 piezas del arco. Pasa al M3, donde el video enseña la anatomía del equipo.

#### M1 MG2 · «Control del Haz» (reemplaza a Beam Master)
- **Estado (2026-12-10):** ✅ Cumple (`Juegos/M1/JuegoControlDelHaz`, `Logica/ControlDelHaz`). La ficha se corrigió abajo para que el criterio de éxito coincida con el código.
- **Video:** M1 V2 (cátodo y ánodo, 99 % calor y 1 % rayos X, kVp = penetración, mA = cantidad, más mA = más dosis, Compton, un paso atrás = ¼ de la dosis).
- **Lección:** elegir la técnica según el grosor y verificarla **en la imagen**, gastando la menor dosis posible.
- **Verbo:** **ajustar y disparar** (kVp, mA y colimación con perillas sin meta; pedal sostenido).
- **Pantalla:** el monitor (K1) grande, una consola mínima, la temperatura del ánodo, el dosímetro del paciente y del operador, y el botón "paso atrás".
- **Casos:** grosor y anatomía (muñeca de adulto, hombro, hombro de paciente obeso, fémur de niño, pelvis de adulto, pelvis delgada). El rango correcto sale **del caso** y nunca se muestra.
- **Éxito:** un disparo con kVp y mA dentro de la ventana del caso, campo colimado (≤ 60 %), desde 2 m, sostenido de 0,4 a 1,5 s y sin bloquear el ánodo. Más mA o más pedal del necesario es `CH_EXCESS_DOSE`. La comparación con la referencia (1 disparo experto de 0,6 s) no decide el éxito: alimenta el bono de eficiencia.
- **Errores:**
  - `CH_UNDERPENETRATED`
  - `CH_WASHED_OUT`
  - `CH_NOISY`
  - `CH_EXCESS_DOSE`
  - `CH_ANODE_BLOCKED`
  - `CH_NO_COLLIMATION`
  - `CH_NO_STEP_BACK`
- **Juice clínico:**
  - La imagen "revela" el hueso cuando la técnica es la justa.
  - Los clics del dosímetro se calman al dar el paso atrás.
  - El ánodo se enrojece con el pedal sostenido.
- **Fuera:** las "[META]" impresas, los puntos por tocar controles y los textos del tutor fijos por posición (los errores E1 y E2 de la auditoría).

#### M1 MG3 · «Comando Isocentro» (se conserva la idea y se le agrega consecuencia)
- **Estado (2026-12-10):** ✅ Cumple (`Juegos/M1/JuegoComandoIsocentro`, K4).
- **Auditoría (2026-12-11):** el monitor ya no se rotula «CENTRADA» o «DESCENTRADA» (ahora «IMAGEN PREVIA AL AJUSTE» y «LIH · ÚLTIMA IMAGEN») y el título del dictado ya no muestra el código interno «(K4)».
- **Video:** M1 V3 (lenguaje espacial, traslaciones longitudinal, horizontal y vertical, rotación orbital, angulación, isocentro y orden en bucle cerrado).
- **Lección:** dictar órdenes exactas centra la imagen en menos disparos (Yeo 2014: de 12 a 6).
- **Verbo:** **dictar** (K4).
- **Pantalla:** el monitor con la fractura descentrada, el dictado y el contador de disparos.
- **Casos:** dirección y magnitud del desplazamiento, la proyección pedida (centrar, lateral verdadera, oblicua) y la orientación del paciente (izquierda o derecha cambian la respuesta).
- **Éxito:** lograr la proyección dentro del presupuesto de disparos.
- **Errores:**
  - `IC_AMBIGUOUS_ORDER`
  - `IC_WRONG_DIRECTION`
  - `IC_SHOT_BUDGET`
- **Juice clínico:** el arco se mueve en el plano según la orden; la orden vaga produce un movimiento torpe y una imagen inútil que cuesta un disparo.

### Módulo 2. Riesgos, dosis y protección

#### M2 MG1 · «Centinela Dosimétrico»
- **Estado (2026-12-10):** ✅ Cumple (`Juegos/M2/JuegoCentinelaDosimetrico`, `Logica/CentinelaDosimetrico`). Si el tramo falla, se repite completo.
- **Video:** M2 V1 (determinístico y estocástico, ALARA, cristalino 20 mSv/año, dosimetría activa frente a pasiva).
- **Lección:** el dosímetro activo sirve para **corregir en vivo**: tiempo (pulsado) y distancia (1/d²).
- **Verbo:** **arrastrar** al equipo y alternar entre pulsado y continuo mientras transcurre la cirugía.
- **Pantalla:** la sala (K3) en tiempo real. El cirujano virtual pisa el pedal a ritmo variable y las barras de cada persona suben.
- **Tensión del diseño:** el ayudante debe **seguir alcanzando el campo** cuando se lo pide la cirugía. No sirve mandar a todos lejos.
- **Casos:** tipo de cirugía (pelvis lateral, tibia, cadera prolongada), quién está más expuesto y el ritmo de disparos.
- **Éxito:** terminar con todos bajo el umbral proyectado y con las tareas del ayudante cumplidas.
- **Errores:**
  - `DS_CONTINUOUS_EXPOSURE`
  - `DS_TOO_CLOSE`
  - `DS_TASK_ABANDONED`
  - `DS_LENS_THRESHOLD`
- **Juice clínico:** Geiger por persona y barras que bajan **al arrastrar**: la ley del inverso del cuadrado se siente en la mano.
- **Fuera:** el interruptor "Activar biofeedback" (respuesta regalada) y el botón CONFIRMAR.

#### M2 MG2 · «Escáner de Blindaje»
- **Estado (2026-12-10):** ✅ Cumple desde F6 (`Juegos/M2/JuegoEscannerBlindaje`): grieta del banco que hay que tocar, vestir arrastrando, frotar sostenido y tela DRF arrastrada.
- **Video:** M2 V2 (atenuación del EPP, control de calidad, gestación, telas DRF).
- **Lección:** inspeccionar el EPP, proteger a una gestante y usar la tela DRF donde corresponde.
- **Verbo:** **señalar** y **arrastrar**.
- **Estaciones:**
  1. **Control de calidad.** La radioscopia de cada delantal se ve en el monitor. Hay que tocar las grietas (algunas sutiles; algunos delantales están sanos) y decidir si se retira o se cuelga.
  2. **Gestante.** Vestir la silueta arrastrando el doble delantal, el collar y las gafas. Desinfectar el collar compartido (gesto de frotar sostenido). Ubicar el **segundo dosímetro debajo del delantal, en el abdomen**.
  3. **Tela DRF.** Colocarla **detrás en la zona de interés y por fuera de ella en ambas caras**, según Cha 2020.
- **Casos:** qué delantales están dañados y dónde, si hay personal gestante y la zona del procedimiento.
- **Errores:**
  - `SI_CRACK_MISSED`
  - `SI_HEALTHY_DISCARDED`
  - `SI_THYROID_NOT_SANITIZED`
  - `SI_FETAL_DOSIMETER_MISPLACED`
  - `SI_PREGNANT_APRON_MISSING` (agregado en F6: el doble delantal era parte de otro código)
  - `SI_DRF_MISPLACED`
- **Fuera:** "Escanear" con la respuesta escrita en texto e interruptores que nombran la acción correcta.

#### M2 MG3 · «Zona Segura 5-P»
- **Estado (2026-12-10):** ✅ Cumple (`Juegos/M2/JuegoZonaSegura`, `Logica/ZonaSegura`), con dos diferencias anotadas abajo.
- **Auditoría (2026-12-11):** la lista 5-P ya no se marca sola en verde cuando la sala está bien: era un veredicto en vivo (pilar 4). Sus marcas aparecen solo con el tutor.
- **Video:** M2 V3 (dispersión, *Hug the Intensifier*, perímetro de 2 m, Protocolo 5-P).
- **Lección:** el 5-P **como en el video y la guía**: Posición, Proximidad, Precisión, Pulsado y Proclamación.
- **Verbo:** **arrastrar** y **ajustar en la sala**. Cada P se cumple **haciéndola en la escena**:
  - **Posición:** girar el tubo para que quede abajo y poner al equipo del lado del detector en lateral.
  - **Proximidad:** acercar el detector al paciente.
  - **Precisión:** colimar.
  - **Pulsado:** elegirlo en la consola.
  - **Proclamación:** tocar «AVISAR ¡DISPARO!»; el aviso vale 6 s y se gasta con el disparo. (La ficha original pedía mantenerlo presionado; se dejó en un toque con ventana para no exigir dos dedos en un teléfono.)

  La lista nombra las cinco P sin marcarlas: comprobar que la sala las cumple es el trabajo del estudiante. Las marcas ● cumplida / ■ pendiente aparecen solo con el tutor.
- **Casos:** AP y lateral, IMC alto, columna lateral, y si hay personal sin EPP.
- **Errores:**
  - `SZ_TUBE_SIDE_EXPOSURE`
  - `SZ_TUBE_ABOVE`
  - `SZ_DETECTOR_FAR`
  - `SZ_PERIMETER_BREACH`
  - `SZ_SILENT_SHOT`
  - `SZ_NO_COLLIMATION` y `SZ_CONTINUOUS_MODE` (agregados en la implementación: sin ellos, Precisión y Pulsado no tenían consecuencia).
- **Fuera:** los botones numerados del 1 al 5 y el error de "orden" (en clínica se verifican los cinco puntos, no hay una secuencia que memorizar, salvo que la proclamación va justo antes del pedal).

### Módulo 3. Anatomía del equipo y cinemática

#### M3 MG1 · «Arquitecto del Haz»
- **Estado (2026-12-10):** ✅ Cumple desde F6 (`Juegos/M3/JuegoArquitectoDelHaz`): piezas arrastradas, tocar el intensificador entre dos imágenes, colimar y medir sobre la LIH.
- **Auditoría (2026-12-11):** el trazo de la etapa 3 cambia de lugar y de ancho con el caso y se ve como un hueco oblicuo entre dos fragmentos. Hay que tocar sus dos bordes: antes dos toques en el centro, o dos en el mismo borde, completaban la medición.
- **Video:** M3 V1 (bloques funcionales, colimador, LIH, II frente a FPD, IA).
- **Etapas:**
  1. **Partes del arco:** arrastrar etiquetas sobre un diagrama 2D (viene de M1).
  2. **II o FPD:** comparar dos imágenes de un clavo recto y tocar la que tiene distorsión en corsé.
  3. **Colimar y planificar sobre la LIH:** cerrar el iris sobre la fractura y medir la reducción sobre la imagen congelada en vez de volver a pisar el pedal.
- **Errores:**
  - `HO_COMPONENT_WRONG`
  - `HO_RECEPTOR_MISMATCH`
  - `HO_UNCOLLIMATED_SHOT`
  - `HO_UNNECESSARY_LIVE_FLUORO`
- **Fuera:** la compensación de altura en un arco no isocéntrico. Ni el video ni las lecturas la enseñan; se puede reconsiderar si se agrega al material.

#### M3 MG2 · «Maestro de Consola»
- **Estado (2026-12-10):** ✅ Cumple desde F6 (`Juegos/M3/JuegoMaestroDeConsola`): la imagen y la dosis del disparo muestran cada ajuste. La piel sobreexpuesta se ve en la imagen y en el texto, no en un diagrama aparte.
- **Auditoría (2026-12-11):** el botón del separador dice su estado («SEPARADOR: EN EL HAZ» o «RETIRADO»), no la orden «RETIRAR SEPARADOR».
- **Baja dosis (2026-12-11):** la consola no tiene un botón de baja dosis: la dosis se baja con la tasa de pulsos (1–8 pps). `MaestroDeConsola.BajaDosis`, una propiedad que ningún control ni regla usaba, se retiró. Agregar el botón sería una decisión de contenido.
- **Video:** M3 V2 (SSD, zoom, baja dosis, Metal Mode y rejilla).
- **Consola:** genérica, con conceptos reales (pps, baja dosis, cine, zoom, Metal Mode, rejilla). Los nombres comerciales aparecen **solo** como dato en el cierre, no como trivia que memorizar.
- **Casos:**
  - **Separador metálico en el haz:** la imagen satura y la dosis se dispara. Se resuelve moviéndolo, colimando o activando Metal Mode.
  - **Paciente pequeño o extremidad delgada:** quitar la rejilla.
  - **Zoom:** se ve que cuesta dosis.
  - **SSD bajo el mínimo:** la piel se marca en rojo en el diagrama.
- **Errores:**
  - `CM_CINE_MODE_USED`
  - `CM_SSD_VIOLATION`
  - `CM_ABC_METAL_OVERDRIVE`
  - `CM_GRID_LEFT_IN`
  - `CM_ZOOM_UNNEEDED`

#### M3 MG3 · «Navegador del Arco»
- **Estado (2026-12-10):** ✅ Cumple (`Juegos/M3/JuegoNavegadorDelArco`, cuatro etapas).
- **Auditoría (2026-12-11):** los frenos se nombran por su color («FRENO ROJO», «FRENO AZUL»…). Antes cada botón traía también el eje, y la leyenda del fabricante sobraba. El dictado ya no muestra «(K4)» y sus flechas se ven (◄ ►).
- **Video:** M3 V3 (palancas y frenos, colisiones, protección de manos, protocolo verbal).
- **Etapas:**
  1. **Liberar el freno correcto.** El movimiento pedido se busca **en la leyenda del equipo del caso**: cada caso trae un equipo con otros colores. Es la corrección de la sección 2.
  2. **Rodear la mesa auxiliar sin chocar,** arrastrando el arco en la vista superior.
  3. **Angular el haz para sacar los dedos del cono** manteniendo centrada la fractura (las manos se ven en el monitor).
  4. **Dictado (K4)** con presupuesto de disparos.
- **Errores:**
  - `KN_WRONG_BRAKE`
  - `KN_STERILE_COLLISION`
  - `KN_HANDS_IN_PRIMARY_BEAM`
  - `KN_AMBIGUOUS_COMMAND`
- **Fuera:** 8-DoF y CLIK.

### Módulo 4. Pelvis y miembro inferior

#### M4 MG1 · «Estación Cadera»
- **Estado (2026-12-10):** ✅ Cumple desde F6 (`Juegos/M4/JuegoEstacionCadera`): el TAD se mide tocando punta y ápex; botones sin cifras.
- **Etapas:**
  1. **Entrar con el arco** entre las piernas en la mesa de tracción (vista superior), sin chocar con los postes.
  2. **Axial translateral:** poner al equipo del lado del detector.
  3. **TAD:** tocar la punta del tornillo y el ápex de la cabeza femoral en AP y lateral. El juego mide; el estudiante decide aceptar o reposicionar (TAD < 25 mm y posición centro-centro o centro-inferior, sin quedar superior).
- **Casos:** lado, tipo AO 31 y posición de la guía (algunas son aceptables).
- **Errores:**
  - `HT_TABLE_POST_COLLISION`
  - `HT_TRANSLATERAL_TUBE_SIDE`
  - `HT_CUTOUT_RISK`
  - `HT_GOOD_POSITION_REJECTED`

#### M4 MG2 · «Ortogonalidad y Láser»
- **Estado (2026-12-10):** ✅ Cumple desde F6 (`Juegos/M4/JuegoOrtogonalidadLaser`), con la etapa 1 replanteada (abajo).
- **Etapas:**
  1. **¿Láser o reparos óseos?** La lista trae la rodilla del caso y una cadera (con su IMC en el contexto). Para cada una se elige con qué apuntar el primer disparo: en rodilla el láser centra al primer disparo y los reparos cuestan dos más (sin error, se paga en el bono); en cadera el láser no ahorra nada y, con IMC alto, la deja descentrada (`KL_LASER_ON_HIP`).
  2. **Lateral condilar verdadera:** rotar la **pierna**, no el arco, hasta que los cóndilos se superpongan **en la imagen**.
  3. **Desplazamiento oculto:** solo se ve en el plano lateral. Aprobar con una sola vista es error.
- **Errores:**
  - `KL_BLIND_SHOT`
  - `KL_LASER_ON_HIP`
  - `KL_MOVED_WHOLE_ARC`
  - `KL_SINGLE_PLANE`
  - `KL_NEEDLESS_CORRECTION` (agregado en F6: pedir corrección cuando la lateral verdadera estaba alineada)

#### M4 MG3 · «Mortaja y Barrido 3D»
- **Estado (2026-12-10):** ✅ Cumple desde F6 (`Juegos/M4/JuegoMortajaBarrido3D`): obstáculos arrastrados y el corte del tornillo cambia con el caso.
- **Etapas:**
  1. **Mortaja:** rotar internamente el tobillo hasta que se abra el espacio claro (no hay número en pantalla).
  2. **Antes del barrido 3D:** verificar el despeje arrastrando los obstáculos fuera del radio de giro.
  3. **Cortes MPR:** recorrer los cortes con un deslizador y **tocar** el tornillo intraarticular (o aprobar si no lo hay).
- **Errores:**
  - `AM_INVALID_MORTISE`
  - `AM_SWEEP_COLLISION`
  - `AM_MISSED_3D_SCREW`
  - `AM_FALSE_SCREW`

### Módulo 5. Miembro superior y columna

#### M5 MG1 · «Hombro y Codo»
- **Estado (2026-12-10):** ✅ Cumple desde F6 (`Juegos/M5/JuegoHombroYCodo`). La colisión del codo se cuenta en la tarjeta de consecuencia; no hay vista del arco chocando.
- **Auditoría (2026-12-11):** el aviso de un toque fuera ya no afirma que hay una punta. Tocar la imagen sigue sin costar: falta decidir una falsa alarma (sección 10.5).
- **F7 (2026-12-12):** tocar la imagen donde no asoma ningún tornillo es una falsa alarma (`SE_FALSE_ALARM`, decisión D2). La misión y la ayuda de la etapa 2 lo avisan.
- **Etapas:**
  1. **Grashey:** angular el arco hasta que la interlínea glenohumeral se abra en la imagen.
  2. **Tornillo del calcar:** rotar el húmero; en algún ángulo el tornillo asoma y hay que detenerse y tocarlo.
  3. **Lateral de codo:** flexionar el codo del paciente en vez de rotar el arco contra la mesa (se ve la colisión).
- **Errores:**
  - `SE_FALSE_AP_SHOULDER`
  - `SE_CALCAR_BREACH_MISSED`
  - `SE_ELBOW_GANTRY_COLLISION`
  - `SE_FALSE_ALARM`: tocó la imagen donde no asoma ningún tornillo (desde el 2026-12-12).

#### M5 MG2 · «Muñeca y Manos Fuera del Haz» (con las correcciones de la sección 2)
- **Estado (2026-12-10):** ✅ Cumple desde F6 (`Juegos/M5/JuegoMunecaMiniArco`), con la etapa 3 sin vista superior (abajo).
- **Auditoría (2026-12-11):** el aviso de un toque fuera del tornillo sale siempre igual. Antes salía solo cuando había un tornillo con problema, y eso delataba el hallazgo.
- **Etapas:**
  1. **Radio distal con placa volar:** elegir la vista para cada pregunta (PA inclinada ~11° o lateral inclinada ~22° para lo articular; tangencial dorsal para los tornillos dorsales; oblicuas a 45° para la radiocubital distal) y **tocar** el tornillo problemático en la imagen.
  2. **Escafoides:** desviación cubital con extensión.
  3. **Mini arco:** elegir la configuración vertical, ubicarse del lado del detector, manos fuera del haz con pinza larga y nada de guante plomado en el haz. En F6 se resolvió con cuatro controles de estado (sin marca de acierto) y un disparo cuya imagen muestra los dedos o el guante y cuya dosis cae en un dosímetro de anillo; la vista superior arrastrando mano y pinza queda como mejora.
- **Errores:**
  - `WM_DORSAL_SCREW_MISSED`
  - `WM_DRUJ_SCREW_MISSED`
  - `WM_WRONG_VIEW`
  - `WM_HAND_IN_BEAM`
  - `WM_LEAD_GLOVE_IN_BEAM`

#### M5 MG3 · «Desafío Espinal»
- **Estado (2026-12-10):** ✅ Cumple desde F6 (`Juegos/M5/JuegoDesafioEspinal`): gesto doble real (cabeza sostenida + pedal o barra espaciadora).
- **Etapas:**
  1. **Paralelaje:** centrar la vértebra hasta que los platillos dejen de verse dobles.
  2. **Lateral:** en el momento del disparo, **sostener** el giro de cabeza a la vez que el pedal (gesto doble), con gafas y manos fuera.
  3. **CBCT axial:** tocar el tornillo que rompe la cortical medial.
- **Errores:**
  - `SP_PARALLAX_ERROR`
  - `SP_NO_HEAD_TURN`
  - `SP_HANDS_IN_BEAM`
  - `SP_PEDICLE_BREACH_MISSED`

---

## 5. Arquitectura técnica (como quedó)

- **Escena única `Simulador`**, la única en `EditorBuildSettings`. `Nucleo/Cascaron` lee `step=` (de `m1_s1` a `m5_s3`), busca el juego en `Nucleo/RegistroDeJuegos` y lo arma; un paso no registrado muestra un aviso (el respaldo a escenas antiguas se quitó en F6). El catálogo manda `scene: 'Simulador'` en los 15 pasos; `scene` sigue en la URL y en `simulator_attempts` por compatibilidad.
- **Carpetas** (bajo `Simulador_ArcoEnC_M01/Assets/`):
  - `Simulador/Nucleo`: `Cascaron`, `JuegoBase`, `RegistroDeJuegos`, `ReportePlataforma`.
  - `Simulador/Kit`: K1 a K6, más `Perilla`, `Ui` y `AudioSimulador`.
  - `Simulador/Logica` (ensamblado sin motor, `noEngineReferences`): reglas de cada juego y física de dosis.
  - `Simulador/Juegos/M1..M5`: una vista por juego. El juego de prueba `Juegos/Dev` se borró el 2026-12-11.
  - `Simulador/Pruebas`: pruebas de EditMode de las reglas.
  - `Plataforma/`: contrato web (`PuentePlataforma`), paleta y builder WebGL.
- **Interfaz:** uGUI con TextMeshPro, construida en código. LiberationSans no trae «…», ✔, ✘, ◀ ni ▶: se usan ●, ■, ◄ y ►, y el desborde es `Truncate`.
- **Lógica separada de la vista:** las reglas viven en clases sin `MonoBehaviour` y tienen pruebas. En F6 el juicio de los juegos de lectura de imagen pasó a `Logica/` (grietas, vistas de la muñeca, camino del haz, cortes MPR); quedan en la vista la geometría de algunos toques (punta del tornillo, ápex) y el dibujo de las imágenes.
- **Casos:** los 15 bancos del servidor (`server/config/simulatorCases/`) tienen los campos que leen los juegos y mantienen `reviewStatus: pendiente_revision_clinica`. La referencia experta de cada caso la calcula el juego con su propia lógica, no viene en el banco.
- **Rendimiento (medido el 2026-12-10 con `npm run profile:webgl`, build de producción):** en PC 1366×768, 56,6–56,7 fps, p95 18,3–18,5 ms y carga de 1,2–2,0 s; en un celular emulado (844×390 táctil, CPU ×6, 4G), 56,7–57,0 fps, p95 18,2–18,3 ms, ≤ 0,3 % de cuadros sobre 33 ms y carga de 11–12,5 s (la descarga por 4G). El simulador 3D daba 28–39 fps en ese mismo perfil. La memoria WASM reservada sigue en 96 MB. **Falta medir en teléfonos y tabletas reales** (decisión del 2026-12-02).

## 6. Plan de construcción

Una rama por etapa; cada una se compila, se construye en WebGL y se prueba en el navegador.

| Etapa | Contenido | Estado (auditoría 2026-12-10) |
|---|---|---|
| **F0** | Escena única, cargador por paso con respaldo a las escenas antiguas, núcleo, K2, K5 y K6 | ✅ Hecha (`f816bbd`) |
| **F1** | K1 (monitor) y **M1 MG2 Control del Haz**: primera rebanada vertical y punto de control con el usuario | ✅ Hecha (`376333f`). Punto de control: se mantuvo el balance de puntaje |
| — | Reorganización de carpetas de Unity (Simulador, Plataforma, Legado) | ✅ Hecha (`f653e97`) |
| **F2** | K3 (sala) más M1 MG1, M2 MG1 y M2 MG3 | ✅ Hecha (`9087176`) |
| **F3** | K4 (dictado) más M1 MG3 y M3 MG3 | ✅ Hecha (`73bc79f`) |
| **F4** | M2 MG2, M3 MG1, M3 MG2, M4 MG1 a MG3 y M5 MG1 a MG3 | ⚠ Hecha en código (`04060e0`), **sin cumplir sus fichas**: 7 parciales y 2 que no cumplen (sección 9.2) |
| **F5** | Bancos nuevos, E2E, perfil de rendimiento, borrado de lo antiguo y DOCUMENTATION | ✅ Cerrada en F6 (el perfil y el resto de `Cascaron` quedaron hechos ahí) |
| **F6** | Corregir F4 con las reglas del pilar 4 y cerrar los pendientes de F5 | ✅ Hecha el 2026-12-10 (sección 9.5). Pendiente: teléfonos reales y la vista superior del mini arco |

## 7. Lo que necesita al equipo clínico

1. Validar las correcciones de la sección 2 y los puntos marcados "por confirmar".
2. Revisar las imágenes procedimentales (cóndilos, platillos, tornillos, pelvis, fémur). Hoy son esquemáticas.
3. Revisar los 90 casos (6 por fase × 15).
4. Revisar los textos de Dra. Nova y del tutor de cada juego (son los que dan las cifras).

---

## 8. Cierre de la migración: de dónde venimos y dónde estamos

| Aspecto | De dónde venimos (legado 3D) | Dónde estamos (simulador 2D único) |
|---|---|---|
| **Escenas en Unity** | 5 escenas 3D (`Modulo01`–`Modulo05`) con `WebSceneRouter` y `CArmRig` | 1 escena 2D (`Simulador.unity`). `Assets/Legado/`, `WebSceneRouter` y el respaldo de `Cascaron` borrados; el catálogo usa `scene: 'Simulador'` |
| **Interfaz y arquitectura** | `CArmUIController` (2.255 líneas), `CArmSceneSetupWizard` (1.881), `ModuleSceneHudController` y 4 binders mezclando lógica y UI | Núcleo (`Cascaron`, `JuegoBase`, `RegistroDeJuegos`) + kits K1–K6 + 15 vistas |
| **Diseño de los 15 juegos** | 12 de 15 basados en formularios, metas impresas y escenas 3D estáticas | Los 15 cumplen su ficha desde F6: la imagen, la sala o el dictado dan la retroalimentación y las metas solo aparecen con el tutor |
| **Datos clínicos** | Cifras sin fuente o erróneas (`25x` en lateral, `10x` en mini arco, código universal de colores de frenos, `8-DoF`/`CLIK`) | Corregidas según la sección 2 (`leyendaFrenos` por fabricante en `m3_s3`, Cha 2020 en `m2_s2`, Yeo 2014 en `m1_s3`, sin `8-DoF` ni porcentajes por marca). Las lecturas, la guía de bolsillo y los guiones usan esas cifras desde el 2026-12-10; el video M2 V3 publicado sigue diciendo 25x |
| **Pruebas** | Sin pruebas de EditMode | **59/59** EditMode (`ArcoC.Simulador.Pruebas`), **78/78** unitarias de Node y **238/239** E2E contra el build WebGL de producción (la que faltó era un choque de fechas de la suite 53, ya corregido), todo el 2026-12-11 |
| **Rendimiento** | 28–39 fps en el celular emulado (CPU ×6) | ~57 fps y p95 de 18 ms en ese mismo perfil (sección 5) |

---

## 9. Auditoría del 2026-12-10

### 9.1 Qué se revisó

- Los 15 juegos registrados en `RegistroDeJuegos` contra su ficha de la sección 4: verbo, etapas, qué se muestra y qué texto ve el estudiante.
- Los códigos de error de la sección 4 contra los del código: **coinciden todos**. La implementación agregó dos (`SZ_NO_COLLIMATION`, `SZ_CONTINUOUS_MODE`), ya anotados en la ficha.
- Las afirmaciones del cierre: pruebas (se volvieron a correr), legado borrado, perfil de rendimiento y build WebGL.
- No se jugó cada partida en el navegador: los veredictos salen de leer el código de cada vista. Lo que dice "por confirmar jugando" requiere una partida real.

### 9.2 Hallazgos por juego (los 9 de F4)

| Juego | Veredicto | Qué falla contra la ficha |
|---|---|---|
| **M2 MG2 Escáner de Blindaje** | ⚠ Parcial | La radioscopia del delantal está bien, pero tocar la grieta no cuenta para nada (`grietaTocada` no se evalúa) y la grieta sale siempre en el mismo sitio (no hay "sutiles"). Los botones dicen la respuesta: "Retirar de servicio (fisurado)". Las estaciones 2 y 3 son interruptores que nombran la acción correcta ("2.º dosímetro en abdomen bajo el delantal", "Tela DRF detrás en la ROI") más CONFIRMAR, justo lo que la ficha manda quitar. Faltan la silueta para vestir, el gesto de frotar y colocar la tela arrastrándola. La misión dicta las tres respuestas. |
| **M3 MG1 Arquitecto del Haz** | ⚠ Parcial | La etapa 1 es un botón cuyo texto es la respuesta ("Bloques: tubo → colimador → paciente → receptor"); la ficha pide arrastrar etiquetas al diagrama. Trae la compensación de altura, que la ficha dejó **fuera**, y además muestra la desviación en cm. "Disparar en vivo / Confirmar sobre LIH" es una pregunta de dos opciones, no planificar sobre la imagen congelada. II/FPD con dos botones es aceptable, pero más débil que tocar la imagen distorsionada entre dos. |
| **M3 MG2 Maestro de Consola** | ⚠ Parcial | La consola con perillas e interruptores está bien y el monitor satura con metal. Pero el rótulo del monitor dice el veredicto ("ABC SATURADO" / "CONSOLA OPTIMIZADA") y la misión dicta la configuración ("sin Modo Cine ni zoom innecesario"). El zoom y la SSD no se ven en la imagen ni en un diagrama (la ficha pedía la piel marcada en rojo). |
| **M4 MG1 Estación Cadera** | ⚠ Parcial | La entrada con el poste (K3) y la medición del TAD tocando el monitor existen. Los botones de lado ponen "● … (DETECTOR)" solo cuando es lo correcto, y "Aceptar guía (TAD < 25 mm)" trae la cifra que el estudiante debía recordar. |
| **M4 MG2 Ortogonalidad y Láser** | ❌ No cumple | Los botones dicen la respuesta ("Rodilla con láser", "Cadera: reparos", "Cadera con láser") y **"Cadera: reparos" llama a lo mismo que "Rodilla con láser"** (`DecidirLaser(true, false)` en los dos: error de código). La decisión no cuesta disparos. "Rotar el arco completo" es un botón trampa: solo suena y se cobra al cerrar, sin que la imagen muestre por qué. El rótulo del monitor delata el hallazgo ("LATERAL: DESPLAZAMIENTO") y el texto de estado dice "ALINEADOS". El campo del caso `hipPatientObese` solo se usa para el láser en cadera. |
| **M4 MG3 Mortaja y Barrido 3D** | ⚠ Parcial | La mortaja con perilla sin número y los cortes MPR con toque cumplen. Despejar el radio de giro es un botón ("Despejar cables y soportes"); la ficha pide arrastrar los obstáculos. |
| **M5 MG1 Hombro y Codo** | ⚠ Parcial | La Grashey con perilla y el calcar con toque en el monitor cumplen. "Confirmar Grashey" es un botón de verificar. El codo es una elección entre dos botones y la opción correcta tiene el color de acción (`Ui.Accion`) y la otra no: el color delata la respuesta. La colisión no se ve. |
| **M5 MG2 Muñeca y Manos Fuera del Haz** | ❌ No cumple | Siete interruptores que alternan entre la opción correcta (con ●) y una sola alternativa: "● Mini arco: VERTICAL", "● Lado DETECTOR", "● Sin guante plomado en el haz". Las vistas alternan entre la correcta y "PA inclinada 11°". Más un botón de verificar. La misión dicta todas las respuestas. Es el formulario que el rediseño quería eliminar. |
| **M5 MG3 Desafío Espinal** | ⚠ Parcial | El paralelaje con perilla y el CBCT con toque cumplen. "Sostener giro de cabeza + disparar lateral" es un botón, no el gesto doble sostenido de la ficha. Gafas, manos y tracción son interruptores con ● en la opción correcta. |

**Los otros 6 (F1–F3) cumplen** su ficha: verbo único, el monitor o la sala como retroalimentación, metas solo con el tutor y reglas con pruebas.

### 9.3 Hallazgos generales

1. **Pilar 4 roto en F4 por la interfaz** (sección 1, "Cómo se comprueba el pilar 4"): marcas ● como veredicto, botones con la respuesta, rótulos del monitor con el hallazgo y misiones que dictan la solución.
2. **Pruebas desparejas:** F4 tiene 9 pruebas para 9 juegos y parte del juicio vive en la vista, sin pruebas.
3. **Resto del legado en `Cascaron`** (*resuelto en F6*): `EscenasAntiguas` y `AbrirEscenaAntigua` intentan cargar escenas borradas. Un paso no registrado debería mostrar un aviso, no cargar una escena que no existe.
4. **`simulatorCatalog.js` todavía manda `scene: 'Modulo0N'`** (*resuelto en F6: `'Simulador'`; los `minigameId` se mantienen por la analítica*) y conserva `minigameId` antiguos en 13 de los 15 pasos (por ejemplo `M04_MG2_KneeLaserAlignment`). Los `minigameId` pueden quedarse por continuidad de la analítica, pero hay que decidirlo; `scene` sobra.
5. **Sin opción para reducir el movimiento en el simulador** (pilar 7). *Resuelto en F6.*
6. **Rendimiento sin medir** desde que se quitó el 3D. *Medido en F6 (sección 5); faltan los teléfonos reales.*
7. **Publicación (resuelto con esta auditoría):** `main` tenía 7 commits sin subir a `origin` y quedaban las ramas `feature/simulador-f2-modulo1`, `-f3-dictado` y `-f4-lectura-imagen` ya fusionadas. Se publicó `main` y se borraron las ramas.

### 9.4 Etapa F6: qué hay que hacer

En orden de prioridad. Cada punto se cierra cuando la ficha de la sección 4 se cumple y el juego pasa las reglas del pilar 4.

1. **Muñeca y Ortogonalidad (no cumplen).**
   - Muñeca: la pregunta de cada caso ("¿hay un tornillo dorsal largo?") se responde eligiendo la vista con una perilla de inclinación y tocando el tornillo en la imagen. El mini arco se arma en una vista superior (K3) arrastrando la mano y la pinza.
   - Ortogonalidad: corregir el error de los dos botones iguales. La elección láser/reparos pasa a ser "con qué apuntas el siguiente disparo", y equivocarse cuesta disparos. Quitar el rótulo delator del monitor.
2. **Escáner de Blindaje:**
   - Las grietas salen del banco (posición y sutileza), y tocarla es obligatorio para retirar.
   - Se viste una silueta arrastrando las prendas.
   - Frotar sostenido para desinfectar.
   - La tela DRF se arrastra sobre un diagrama con la zona de interés.
3. **Quitar los veredictos de la interfaz en los 9 juegos de F4:**
   - ● solo como estado.
   - Botones con el gesto, no con la respuesta.
   - Rótulos del monitor neutros.
   - Misiones con el objetivo.
   - Mismo color para las opciones de una elección.
4. **Etapas que faltan:**
   - Bloques del arco arrastrando etiquetas y planificar sobre la LIH (Arquitecto).
   - Arrastrar los obstáculos (Mortaja).
   - Gesto doble sostenido (Espinal).
   - Colisión visible en el codo (Hombro).
   - Piel en rojo por SSD (Consola).
   - Decidir si la compensación de altura de Arquitecto se queda: si se queda, cambiar la ficha.
5. **Mover el juicio de F4 a `Logica/` y probarlo** con la misma vara que F0–F2: un caso bien resuelto, cada código de error y un distractor por juego.
6. **Cerrar F5:**
   - Quitar el respaldo a escenas antiguas de `Cascaron`.
   - Limpiar `scene` del catálogo.
   - Medir el rendimiento 2D (`npm run profile:webgl` y teléfonos reales).
   - Agregar la opción de reducir el movimiento.
7. **Después de F6:** jugar las 15 partidas en el navegador con el build de producción y repetir esta auditoría.

### 9.5 Resultado de F6 (2026-12-10)

Ramas `feature/simulador-f6-pilar4`. Cada juego se jugó en el editor con la CLI de Unity (casos del banco real, errores provocados a propósito y el tutor al tercer error) y el build de producción se probó con las suites E2E del simulador.

| Punto de 9.4 | Qué se hizo |
|---|---|
| 1. Muñeca y Ortogonalidad | Rehechos. Ortogonalidad: centrado con costo en disparos, rotar pierna o arco, decisión con la última imagen, error de los dos botones iguales corregido, código `KL_NEEDLESS_CORRECTION`. Muñeca: preguntas respondidas con la proyección y tocando el tornillo, escafoides con perillas, mini arco con imagen y dosímetro de anillo. |
| 2. Escáner de Blindaje | Grietas del banco que hay que tocar, vestir arrastrando, frotar sostenido, tela DRF arrastrada; código `SI_PREGNANT_APRON_MISSING`. |
| 3. Veredictos fuera de la interfaz | En los 9: sin ● de acierto, botones con el gesto, rótulos neutros del monitor, misiones con el objetivo y opciones del mismo color. La imagen cambia solo al disparar y cada disparo cuesta dosis. |
| 4. Etapas que faltaban | Bloques arrastrados y planificación sobre la LIH (Arquitecto), obstáculos arrastrados (Mortaja), gesto doble (Espinal), piel sobreexpuesta y dosis relativa (Consola). La compensación de altura de Arquitecto **se quitó** (la ficha la dejaba fuera). **No se hicieron:** la vista superior del mini arco (Muñeca) ni una vista de la colisión del codo (Hombro); las dos se cuentan con texto. |
| 5. Juicio en `Logica/` con pruebas | 4 archivos de prueba nuevos (`OrtogonalidadTests`, `MunecaTests`, `EscannerTests`, `F6LecturaTests`): de 47 a 59 pruebas. Una lee el banco real `m2_s2.json`. |
| 6. Cerrar F5 | Respaldo de `Cascaron` quitado, `scene: 'Simulador'` en el catálogo (suites 19 y 26 al día), movimiento reducido, rendimiento medido y menú de desarrollo en dos columnas. |
| 7. Jugar las 15 en el navegador | ✅ Hecho el 2026-12-11 (`DOCUMENTATION.md` §15.3.11): un estudiante nuevo recorrió el curso en Chromium con la plataforma real y jugó las 15 partidas con puntos dentro del iframe, con un build WebGL de desarrollo que trae el puente de pruebas. Las 15 llegaron a la API con nivel *perfect* (+10 puntos cada una) y cada paso quedó finalizado. Antes (2026-12-10) solo `m1_s1` se había jugado completo en el navegador, en las suites E2E. |

**Lo que queda:** medir en teléfonos y tabletas reales; la revisión clínica de los 90 casos y de las imágenes esquemáticas. Las 15 partidas completas ya se jugaron en el navegador con la plataforma (2026-12-11).

---

## 10. Auditoría del 2026-12-11

### 10.1 Qué se revisó

- Los 15 juegos contra los dos documentos que iniciaron el trabajo: esta ficha (pilares de la sección 1 y fichas de la sección 4) y [auditoria_game_feel_minijuegos.md](auditoria_game_feel_minijuegos.md): errores E1–E6, sistemas S1–S3, reglas R1–R5, propuestas por juego, lo que no había que tocar y el plan P0–P5.
- **Cómo:** se leyó el código de cada vista, de `Kit/` y de `Logica/`, y los 15 bancos. Los juegos corregidos se jugaron en el editor con la CLI de Unity: casos del banco real, el tutor provocado con tres errores, toques fuera del blanco y capturas de pantalla. Después se compiló el build WebGL de producción y se corrió contra él la suite E2E completa: 238 de 239. La que falló no era del simulador: la suite 53 eligió al azar un día del resumen diario ya usado en la base de desarrollo. Se amplió el rango de días y pasó 4/4.
- **Comprobaciones de todo el conjunto:**
  - Los códigos de error de la sección 4 coinciden con los del código, sin faltantes en ningún sentido.
  - Cada `MostrarMeta` está dentro de `AlActivarTutor`.
  - Los 15 bancos tienen 6 casos y varían el dato que decide. En `m3_s1` el banco solo varía el receptor; el trazo de la etapa 3 sale del id del caso (10.3). `m1_s3` deja fijo el presupuesto de disparos y `m1_s2` la colimación, que no deciden esos casos.

### 10.2 La auditoría de origen, punto por punto

| Punto | Estado | Cómo quedó |
|---|---|---|
| E1 Textos del tutor fijos por posición | ✅ | El tutor de cada juego se arma con los datos del caso sorteado. |
| E2 Puntos por tocar un control | ✅ | Solo puntúan los casos resueltos (`SesionDeJuego`). |
| E3 El tercer error no se registraba | ✅ | `SesionDeJuego` registra cada fallo, descuenta y activa el tutor en los 15. |
| E4 Anatomía equivocada en el monitor | ✅ | Cada juego dibuja la anatomía de su caso y rotula la proyección (TOBILLO, VÉRTEBRA, LATERAL, CADERA AP, HOMBRO AP, ESCAFOIDES). |
| E5 El monitor «dispara» antes de validar | ✅ | El destello y la imagen nueva salen de `Ctx.Disparo()`. Cada juego lo llama solo cuando el disparo ocurre, y el disparo cobra su dosis. |
| E6 Nomenclatura del 5-P | ✅ | Las cinco P del video, sin números ni orden que memorizar. Desde esta auditoría la lista tampoco se marca sola (10.3). |
| S1 Monitor que responde | ✅ | K1 en 12 juegos: ruido, lavado, colimación, doble contorno, implantes que se tocan y brillo que cambia con el metal. |
| S2 Dosis visible y audible | ✅ Completada en esta auditoría | Ya había pedal sostenido con pitido (4 juegos), clics del dosímetro según la tasa (6 juegos) y un cierre con «TU DOSIS» frente a la referencia. **Faltaba:** 7 juegos no mostraban la dosis durante la partida y los disparos de un toque no sonaban (10.3). |
| S3 Sala vista desde arriba | ✅ | K3 en Sala Segura, Centinela, Zona Segura, Estación Cadera y Navegador. |
| R1 Metas solo con el tutor | ✅ | Comprobado en los 15. |
| R2 Rótulos neutros | ✅ | Quedaban rótulos y colores que delataban la respuesta en 5 juegos, y avisos de toque que delataban el hallazgo en 2; se corrigieron (10.3). |
| R3 Todos los errores juntos | ✅ | Una sola tarjeta de la Dra. Nova con todos los errores del intento. |
| R4 Primero la consecuencia | ✅ | La imagen, la sala o el dosímetro cambian antes de la tarjeta. |
| R5 Juice de puntaje separado del clínico | ⚠ Aceptable | El «+N» y su ráfaga verde salen junto al puntaje, en pequeño. Las chispas cian salen en cada disparo, acierte o no, así que no premian nada. El momento grande es la imagen y el cierre del caso. |
| Propuestas por juego (§6 de origen) | ⚠ Casi todas | **No se hicieron:** la silueta del operador (Sala Segura), el esquema del arco con las palancas (Navegador), la colisión del codo (Hombro) y la vista superior del mini arco (Muñeca). Comando muestra el resultado de la orden con la imagen que se desplaza, no con el arco animado; la ficha no lo pide. Maestro de Consola usa una consola genérica y no el aspecto de cada marca: lo decidió la ficha (sección 4). |
| Lo que no había que tocar (§7 de origen) | ✅ | Bancos de 6 casos, tutor al tercer error con lectura obligatoria, presión en tiempo real (Centinela), presupuesto de disparos (Navegador), constructor de órdenes, `HudJuice` y el cian de los videos. |
| P0–P4 | ✅ | Hechos entre F0 y F6; P2 se completó en esta auditoría. |
| P5 Voz de la Dra. Nova | ❌ | No se hizo: requiere producir el audio y decidir cada línea. |
| «Cómo medir» | ⏳ | La analítica por caso ya registra los errores por código y el tutor. Falta la línea de base con estudiantes reales. |
| Revisión clínica | ⏳ | Los 15 bancos siguen en `pendiente_revision_clinica`. Las imágenes esquemáticas también esperan revisión. |
| Presentador del video M3 V3 (§3.6 de origen) | ❓ Sin decidir | Lo presenta otro médico; en el juego toda la guía es de la Dra. Nova. Es una decisión de contenido. |

### 10.3 Defectos encontrados y corregidos

| Juego o pieza | Defecto | Corrección |
|---|---|---|
| Zona Segura 5-P | La lista 5-P se marcaba sola en verde cuando la sala estaba bien: un veredicto en vivo (pilar 4). | Sin tutor, la lista solo nombra las cinco P. Las marcas ● cumplida / ■ pendiente aparecen con el tutor. La misión y el texto del tutor lo dicen. |
| Sala Segura | La prenda que faltaba se pintaba en ámbar: señalaba el peligro antes de que el estudiante lo buscara. | Mismo color con la prenda puesta o sin ella; solo se pone rojo lo que el estudiante marcó. |
| Maestro de Consola | El botón del separador decía «RETIRAR SEPARADOR», una orden. | Dice el estado: «SEPARADOR: EN EL HAZ» o «RETIRADO». |
| Navegador del Arco | Cada botón de freno traía el color y el eje que libera, así que la leyenda del fabricante sobraba. | Los botones dicen «FRENO ROJO», «FRENO AZUL»…, y el eje se busca en la leyenda. («Freno» concuerda con todos los colores; «palanca roja» no.) |
| Comando Isocentro | El monitor decía «LIH · CENTRADA» o «DESCENTRADA»: el hallazgo escrito. | «IMAGEN PREVIA AL AJUSTE» o «LIH · ÚLTIMA IMAGEN». |
| Hombro y Codo | El aviso de un toque fuera decía «Toca justo sobre la punta que sale», que afirma que hay una punta. | «Ahí no asoma ningún tornillo. Si ves una punta salir de la cabeza humeral, tócala justo encima.» |
| Muñeca y Manos | El aviso de un toque fuera del tornillo salía solo cuando había un tornillo con problema: delataba el hallazgo. | Todo toque sobre un tornillo se juzga, y todo toque fuera, sobre la placa, recibe el mismo aviso. |
| Arquitecto del Haz | El trazo de la etapa 3 era el mismo en todos los casos (pilar 6). Además, las puntas redondeadas de los fragmentos tapaban el hueco: la fractura no se veía, y dos toques en el centro, o dos en el mismo borde, completaban la medición. | El trazo cambia de lugar y de ancho con el caso. Los fragmentos se dibujan con un trazo oblicuo entre ellos. Cada toque mide el borde más cercano si cae a menos de 3/8 del ancho, y hay que medir los dos. |
| Dictado (Comando y Navegador) | El título mostraba «(K4)», el código interno del kit. Las flechas ◀ ▶ salían como cuadros: la fuente no las trae. | Sin el código; flechas ◄ ►. |
| Maestro de Consola | Al resolver un caso, la marca del equipo salía como en el banco: «GE_OEC». | «GE OEC». |
| Dosis (los 15) | 7 juegos no mostraban la dosis durante la partida, y los disparos de un toque no sonaban. | La barra superior muestra la dosis y los disparos en los 15 («Tu dosis: 2,4 µSv · 3 disparos»): se actualiza 4 veces por segundo y rebota con cada disparo. Cada disparo de un toque suena con un pitido corto; el pedal sostenido conserva el suyo. |
| Movimiento reducido (pilar 7) | El destello del borde, el destello de pantalla completa y el rebote del cartel de cierre no respetaban la opción. | Los tres la respetan. |

### 10.4 Limpieza

- **Unity:**
  - El juego de prueba `Juegos/Dev` y su entrada en `RegistroDeJuegos` (con `SoloDesarrollo`).
  - `Assets/Settings/InputSystem_Actions`, que nada usaba: la escena usa las acciones por defecto del paquete.
  - Dos entradas colgantes de `EditorBuildSettings` (`com.unity.dt.app-ui` y la de esas acciones).
  - La configuración del AI Assistant, sin el paquete instalado.
  - El paquete `com.unity.2d.sprite`, sin uso.
- **Unity 6.6:** `Log.Info` y `Log.Warn` dependían de `DEVELOPMENT_BUILD`, un símbolo obsoleto (aviso UAC0009). Ahora dependen de `UNITY_INCLUDE_INSTRUMENTATION`.
  - El builder fija la variante del código administrado: Release en producción, Instrumented en desarrollo.
  - En el build de producción el texto de `Log.Warn` no está y el de `[WebLaunch]` sí.
  - El builder guarda los ajustes al terminar. Antes, `ProjectSettings.asset` quedaba con los valores temporales del build.
- **ArcoC:**
  - Los 4 scripts de Python de un solo uso (`scripts/enrich_lecturas*.py`, `generate_rich_scripts.py`, `update_all_guiones.py`). Tenían rutas de otra máquina y el contenido anterior a las cifras corregidas: ejecutarlos habría revertido las lecturas.
  - Las 3 imágenes de `client/public/images/modulo3/` que solo usaba uno de esos scripts.
  - `server/scripts/check_db.js` y `reset_onboarding.js`, de depuración, con un correo de prueba fijo.
  - `public/styles/main.css`, la hoja de estilos anterior a Next.js.
  - Las 18 capturas de `public/screenshots/`, del recorrido anterior y sin enlaces. Las suites 15 y 16 ya no las copian.
  - `COPY public ./public` de `Dockerfile.backend`: el backend no lee esa carpeta.

### 10.5 Lo que queda: decisiones de diseño o de contenido

1. **Objetivos táctiles en teléfono (pilar 8).** Estimado con las anclas de cada control en un teléfono horizontal de 844×390: al menos 45 de 67 controles miden menos de 44 px (alto típico de 12 a 36 px). Los peores son Control del Haz, Maestro de Consola, Desafío Espinal, Hombro y Sala Segura. En una tableta o un portátil miden el doble y casi todos pasan. Corregirlo pide un diseño para teléfono, no un ajuste. **Medido el 2026-12-12** en la escena real: 153 de 200 controles (sección 11.2, punto 1). **Desde el 2026-12-13**, en el diseño compacto, ninguno de los 15 juegos tiene controles de menos de 44 px en 844×390 (sección 11.2, punto 3).
2. **Las vistas que proponía la auditoría de origen:** silueta del operador (Sala Segura), esquema del arco con las palancas (Navegador), colisión del codo (Hombro) y vista superior del mini arco (Muñeca).
3. **Hombro y Codo:** tocar la imagen nunca cuesta, porque no hay código de falsa alarma: se puede tocar por todas partes hasta acertar. Agregar la falsa alarma cambia el puntaje. **Hecho el 2026-12-12** (sección 11, decisión D2).
4. **Voz de la Dra. Nova (P5)** y el presentador del video M3 V3.
5. **Medir:** la duración real de las partidas (pilar 8: de 3 a 5 minutos), el rendimiento en teléfonos reales y la línea de base de «Cómo medir».
6. **Revisión clínica** de los 90 casos y de las imágenes esquemáticas.

La etapa F7 (sección 11) ordena estos puntos y dice qué decisión necesita cada uno.

---

## 11. Etapa F7: los pendientes de diseño (preparada el 2026-12-12)

Sale de la sección 10.5. Cada punto dice qué hay que hacer, qué decisión necesita antes y cómo se comprueba. Al final va lo que depende de personas de fuera del desarrollo: el equipo clínico, teléfonos reales y estudiantes reales.

### 11.1 Decisiones que hay que tomar antes

| # | Decisión | Opciones | Recomendación |
|---|---|---|---|
| D1 | ¿El simulador se usa en teléfono desde el lanzamiento? En un teléfono horizontal de 844×390, al menos 45 de 67 controles miden menos de 44 px (sección 10.5). | **a)** Sí: rediseño para teléfono de los 15 juegos (11.2, punto 3). **b)** No por ahora: si el lado corto de la pantalla mide menos de 500 px, como en un teléfono, la plataforma recomienda una tableta o un computador antes de abrir un minijuego. Los videos y el examen siguen en el teléfono. **c)** Las dos: el aviso de b) ya, y el rediseño por etapas. | **c)**. El aviso es corto y evita una mala primera experiencia. El rediseño empieza por los 5 juegos con los controles más chicos. |
| D2 | Hombro y Codo: tocar la imagen nunca cuesta. Donde no asoma ningún tornillo sale «Nada señalado», sin descuento, así que se puede tocar por todas partes hasta acertar. | **a)** Tocar la imagen donde no asoma ningún tornillo es un error con código propio, como `SS_FALSE_ALARM` en Sala Segura: cuenta para el tutor y descuenta como los demás. **b)** Un número fijo de toques por caso; al pasarlo, el intento falla. **c)** Dejarlo como está. | **a)**, por coherencia con Sala Segura. Cambia el puntaje de ese juego. |
| D3 | Voz de la Dra. Nova (P5 de la auditoría de origen). | **a)** Grabarla con una persona. **b)** Generarla con ElevenLabs, como la voz de los videos; la auditoría de origen estimó 2 a 3 días más la producción. **c)** Sin voz. | **b)**, si la licencia cubre usar el audio en el simulador: el estudiante oye la misma voz que en los videos. Antes hay que elegir qué líneas van con voz, por ejemplo la presentación, la consecuencia, el tutor y el cierre. |
| D4 | El video M3 V3 lo presenta otro médico, y en el juego toda la guía es de la Dra. Nova. | **a)** Rehacer el video con la Dra. Nova. **b)** Dejarlo así. | Es una decisión de contenido; **a)** da más continuidad. |

**Decidido el 2026-12-12:**
* **D1: c).** El aviso de pantalla chica va ya, y el rediseño para teléfono va por etapas, empezando por los 5 juegos con los controles más chicos.
* **D2: a).** Tocar la imagen donde no asoma ningún tornillo es una falsa alarma (`SE_FALSE_ALARM`): descuenta y cuenta para el tutor.
* **D3 y D4 quedan fuera por ahora.** El simulador sigue sin voz y el video M3 V3 queda como está. Si se retoman, la voz con ElevenLabs es un servicio pago y necesita un sí aparte.

### 11.2 El trabajo

Los puntos 1 y 2 no esperan ninguna decisión. El 3 depende de D1 y el 4 de D2.

1. **Medir los objetivos táctiles en la escena real.** La cifra de la sección 10.5 es una estimación hecha con las anclas de cada control.
   * Falta una herramienta que, en Play y con la CLI de Unity, ponga la vista del juego en 844×390 y mida en pantalla cada control que se toca: botones, perillas, fichas, piezas, zonas donde se suelta algo y el monitor.
   * Entrega, por juego, la lista de controles de menos de 44 px con su tamaño.
   * Sirve para decidir D1 y para comprobar el punto 3.
   * **Hecho (2026-12-12):** `Simulador/Editor/MedidorTactil.cs` (`DOCUMENTATION.md`, sección 15.3.22). Midió los 15 juegos en 844×390: **153 de 200 controles miden menos de 44 px**, y cada juego tiene entre el 58 % y el 100 % de sus controles por debajo. Lo que más se repite: los «−» y «+» de las perillas (unos 22 px de ancho), las fichas de la sala (22×22) y las filas de botones de 20 a 36 px de alto.
2. **Las cuatro vistas que proponía la auditoría de origen.** Hoy lo que muestran se cuenta con texto o con controles de estado.
   * **Sala Segura:** una silueta del operador junto a la sala vista desde arriba, con el delantal, el protector de tiroides y el dosímetro que lleva puestos. Reemplaza la lista de tres prendas de «Tu equipo».
   * **Navegador del Arco:** un esquema del arco con las palancas en su lugar, con los colores de la leyenda del caso. Si se libera la palanca equivocada, se mueve el eje equivocado.
   * **Hombro y Codo:** si el estudiante rota el arco contra la mesa en vez de flexionar el codo del paciente, se ve el choque antes de la tarjeta (regla R4: primero la consecuencia). Hoy solo lo cuenta la tarjeta.
   * **Muñeca y Manos, etapa del mini arco:** una vista superior del mini arco con lo que el estudiante eligió: la configuración, su lado respecto del detector, sus manos y la pinza larga. Hoy son cuatro controles de estado.
   * **Cómo se comprueba:** ninguna vista puede delatar la respuesta (pilar 4). Se juega cada una en el editor con casos del banco y errores provocados, y después en el navegador con `npm run play:webgl`.
   * **Hecho (2026-12-13):** `VistaOperador`, `VistaFrenos`, `VistaCodo` y `VistaMiniArco`, sobre el lienzo común `Kit/Esquema.cs` (`DOCUMENTATION.md`, sección 15.3.24). Al revisarlas apareció que el primer botón de freno del Navegador siempre era el correcto: ahora la leyenda y los botones se barajan en cada caso. Hombro y Codo pasó de dos a tres opciones, las del video `m5_v1`.
3. **El rediseño para teléfono, si D1 es a) o c).** Empieza por los 5 juegos con los controles más chicos: Control del Haz, Maestro de Consola, Desafío Espinal, Hombro y Codo, y Sala Segura.
   * En pantallas chicas, el monitor y la sala ocupan la pantalla y los controles pasan a una franja inferior, todos de al menos 44 px.
   * Ningún control puede tapar lo que el estudiante necesita ver para decidir.
   * Se comprueba con la herramienta del punto 1 y jugando las 15 partidas en el navegador con el perfil `celular`.
   * **Etapa 1 hecha (2026-12-13):** diseño compacto para teléfono (`DOCUMENTATION.md`, sección 15.3.25).
     * **Cuáles:** el medidor del punto 1 cambió la lista. Los 5 con más controles chicos son Centinela Dosimétrico, Ortogonalidad y Láser, Navegador del Arco, Comando Isocentro y Muñeca y Manos. Control del Haz, Maestro de Consola, Desafío Espinal, Hombro y Codo y Sala Segura quedaron para la etapa 2.
     * **Cuándo se usa:** la plataforma pide el diseño compacto (`layout=compact` en la URL del simulador) con el mismo criterio del aviso de pantalla chica.
     * **En los 15 juegos:** la barra superior, los mensajes y las tarjetas de la Dra. Nova, el cierre, las fichas de la sala y el dosímetro tienen controles de 44 px o más y letras más grandes.
     * **En los 5:** el teléfono horizontal tiene poco alto, así que una franja inferior achicaba el monitor. En vez de eso, lo que hay que mirar queda a la izquierda y la columna derecha muestra solo los controles de la etapa en curso, con perillas y dictado de tamaño de teléfono.
     * Ningún control tapa el monitor ni la sala, y la tarjeta de consecuencia se cierra tocándola en cualquier parte. En pantalla completa, «✕ Salir» de la plataforma va en una franja al costado del juego: encima tapaba botones de la esquina de abajo a la derecha.
     * **Se comprobó** con el medidor en seis tamaños, del teléfono en pantalla completa al iframe en la página, y jugando las 15 partidas en el navegador como teléfono y como computador.
   * **Etapa 2 hecha (2026-12-13):** los otros 10 juegos (`DOCUMENTATION.md`, sección 15.3.26). En 844×390, ninguno de los 15 tiene controles de menos de 44 px.
     * **La disposición:** la misma de la etapa 1. En los juegos de una sola pantalla, como Control del Haz, Zona Segura y Maestro de Consola, el lugar se reparte en columnas. En Sala Segura, cada prenda se toca en su nombre y la silueta queda como dibujo.
     * **La sala:** el toque donde se montan dos fichas, o una ficha y el arco, va a la más cercana. Los nombres de las fichas, más grandes y con borde negro, eligen arriba o abajo del disco sin encimarse, y el rótulo del arco va en una placa que elige su esquina.
     * **El aviso de pantalla chica** sigue, por la letra y las imágenes, pero ya no dice que los botones queden chicos.
     * **Se comprobó** con el medidor, en 844×390 en los dos diseños y en otros cinco tamaños en el compacto, y jugando los 15 juegos en el editor en los dos diseños y en el navegador como teléfono y como computador.
4. **La falsa alarma de Hombro y Codo, si D2 es a).** El código va en `Logica/` con su prueba: un caso bien resuelto, una falsa alarma y el tutor al tercer error.
   * **Hecho (2026-12-12):** `HombroYCodo.ClasificarToque` y `SE_FALSE_ALARM` en `Logica/LogicaM5.cs`, con 4 pruebas en `Pruebas/HombroYCodoTests.cs`. Dentro del campo de la imagen, todo toque es una respuesta: sobre la punta visible, la señala; cerca de ella (a menos de 0,30) o sobre el tornillo que asoma, solo se pide precisión, porque el tornillo ya se ve; en cualquier otro lugar, es una falsa alarma. El anillo negro alrededor de la imagen no cuenta.

### 11.3 Lo que depende de personas de fuera del desarrollo

* **Revisión clínica:** los 90 casos y las imágenes esquemáticas (sección 7). Los 15 bancos de `server/config/simulatorCases/` siguen con `reviewStatus: pendiente_revision_clinica`.
* **Teléfonos y tabletas reales:** el rendimiento y el tamaño de los controles en el equipo. La emulación de `npm run profile:webgl` sirve para comparar builds, pero no reemplaza un equipo real.
* **Duración real de las partidas** (pilar 8: de 3 a 5 minutos) y **línea de base de «Cómo medir»**, con los primeros estudiantes.
  * Cada partida ya guarda su duración (`simulator_attempts.time_seconds`) y sus errores por caso.
  * Las partidas del puente de pruebas no sirven para esto porque juegan mucho más rápido que una persona.
* **La voz (D3) y el video M3 V3 (D4)**, si se decide hacerlos.

### 11.4 Orden propuesto

1. Tomar las decisiones D1 a D4. **Hecho el 2026-12-12** (11.1).
2. Hacer la herramienta de objetivos táctiles (11.2, punto 1). **Hecho el 2026-12-12.**
3. Poner el aviso de pantalla chica, si D1 es b) o c). **Hecho el 2026-12-12:** la plataforma lo muestra antes de abrir un minijuego si el lado corto de la pantalla mide menos de 500 px (`DOCUMENTATION.md`, sección 15.3.21).
4. Hacer las cuatro vistas (11.2, punto 2). **Hecho el 2026-12-13** (`DOCUMENTATION.md`, sección 15.3.24).
5. Rediseñar para teléfono los 5 juegos más afectados, y después el resto (11.2, punto 3). **Etapa 1 hecha el 2026-12-13:** los 5 juegos con más controles chicos y lo común a los 15 (`DOCUMENTATION.md`, sección 15.3.25). **Etapa 2 hecha el 2026-12-13:** los otros 10 (sección 15.3.26).
6. Agregar la falsa alarma de Hombro y Codo (11.2, punto 4). **Hecho el 2026-12-12.**
7. Al cerrar: jugar las 15 partidas en el navegador, repetir la auditoría de la sección 10 y medir en equipos reales (11.3).
