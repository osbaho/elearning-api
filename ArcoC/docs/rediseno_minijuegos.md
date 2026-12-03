# Rediseño de los minijuegos del simulador Arco en C

**Fecha:** 2026-12-02 · **Estado:** implementado (etapas F0–F5 completadas en `main`; bancos de casos con `reviewStatus: pendiente_revision_clinica`)
**Antecedente:** [auditoria_game_feel_minijuegos.md](auditoria_game_feel_minijuegos.md)
**Fuentes del curso revisadas:** guiones `docs/guiones/guion_modulo_[1-5].md`, lecturas `client/public/documents/lectura_parte[1-5].pdf`, `guia_rapida_bolsillo.pdf` y fotogramas de los videos de los módulos 1 a 4.

---

## 0. Decisión de fondo: empezar limpio

**Qué se hace:** construir el simulador de nuevo en el mismo proyecto Unity, con una sola escena 2D, y migrar paso por paso. Los 15 minijuegos actuales siguen funcionando mientras se reemplazan. El repositorio guarda la versión anterior.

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

**Qué se reutiliza** (probado y sin deuda):

| Pieza | Uso en el simulador nuevo |
|---|---|
| `Web/WebLaunchContext`, `Web/CaseSession`, `Scorm/ScormBridge` | Contrato con la plataforma: intento, paso, casos sorteados, `phase-result` con `score`, `errors`, `doseMsv` y `timeSeconds`, y `phase-ack`. **Este contrato no cambia.** |
| `Core/Log`, `Data/SessionData` (`ErrorEntry`) | Registro y detalle de errores por caso. |
| `MinigameBase`: puntaje con deuda, registro de errores, tutor al tercer error, congelamiento del tiempo | Se convierte en el núcleo de la nueva clase base, sin el código de escena 3D. |
| `Domain/ThermalAnodeModel`, `RadiationDoseCalculator`, `DosimetryMonitorModel`, `ClosedLoopOrderEvaluator` | Modelos físicos y de órdenes. Se revisan los números (sección 2). |
| `HudJuice` y `ButtonPunch` | Grupo fijo de partículas, curvas de animación y rebote de botones. Pasan a servir el juice clínico. |
| `AudioSFXManager` | Síntesis sin assets. Se amplía con el pitido de exposición sostenido y los clics del dosímetro. |
| `CyanNeonUiFactory` (paleta y fábrica TMP) | Estilo visual. Se depura. |
| `Editor/ArcoCWebGLBuilder`, plantilla `CArmEmbed`, Brotli y DPR limitado | Build y entrega web. |
| Bancos de casos en el servidor (6 por fase, se juegan 3) y la analítica por caso | Se reescriben **los datos** de cada banco. El formato y el sorteo no cambian. |

**Qué se descarta** (tras la migración): las escenas `Modulo01`–`Modulo05`, `CArmSceneSetupWizard`, `Modules2To5SceneBuilder`, `CArmUIController`, `ModuleSceneHudController`, los binders, `AnatomicalTargetManager`, los 15 controladores actuales y los modelos 3D del arco.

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

### Puntaje (igual para los 15)

- **Por caso resuelto:** 25 puntos.
- **Bono de eficiencia por caso:** 0 a 8 puntos, según los disparos y la dosis comparados con la referencia experta del caso.
- **Error:** −10 puntos.
- **Rango:** de 0 a 100; aprueba con 70 o más.
- **Lo que no da puntos:** tocar un control.
- La plataforma conserva su regla de 10, 5 o 0 Puntos de Reserva.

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
| Mini arco en C: **10 veces** más dosis a las manos (Vosbikian 2014) | ⚠ Mal citado. Diez veces es la **salida del equipo por caso** (10 frente a 0,7 mGy). En las manos fue cerca del **doble** | "Cerca del doble en las manos, por usarlo más y más cerca". Ubicarse del lado del detector. En configuración horizontal la mano recibe mucho más | [Vosbikian 2014](https://researchdiscovery.drexel.edu/esploro/outputs/journalArticle/Radiation-exposure-to-hand-surgeons-hands/991021838155204721); [estudio de configuraciones](https://pmc.ncbi.nlm.nih.gov/articles/PMC6917351) |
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

> **Nota sobre los videos.** El video M2 V3 y la guía de bolsillo repiten el 25x, y la lectura 5 repite el 10x del mini arco. El simulador no los usará. Conviene corregir esas cifras en los PDF y en los guiones de los videos que faltan por producir (módulo 4 V3 y módulo 5).

---

## 3. El kit común (se construye una vez y lo usan los 15)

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
- **Voz (fase posterior):** líneas clave grabadas con la misma voz de los videos, siempre con subtítulos.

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
- **Video:** M1 V2 (cátodo y ánodo, 99 % calor y 1 % rayos X, kVp = penetración, mA = cantidad, más mA = más dosis, Compton, un paso atrás = ¼ de la dosis).
- **Lección:** elegir la técnica según el grosor y verificarla **en la imagen**, gastando la menor dosis posible.
- **Verbo:** **ajustar y disparar** (kVp, mA y colimación con perillas sin meta; pedal sostenido).
- **Pantalla:** el monitor (K1) grande, una consola mínima, la temperatura del ánodo, el dosímetro del paciente y del operador, y el botón "paso atrás".
- **Casos:** grosor y anatomía (muñeca de adulto, hombro, hombro de paciente obeso, fémur de niño, pelvis de adulto, pelvis delgada). El rango correcto sale **del caso** y nunca se muestra.
- **Éxito:** imagen diagnóstica con la dosis por debajo de 1,5 veces la referencia y el ánodo sin bloquearse.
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
  - `SI_DRF_MISPLACED`
- **Fuera:** "Escanear" con la respuesta escrita en texto e interruptores que nombran la acción correcta.

#### M2 MG3 · «Zona Segura 5-P»
- **Video:** M2 V3 (dispersión, *Hug the Intensifier*, perímetro de 2 m, Protocolo 5-P).
- **Lección:** el 5-P **como en el video y la guía**: Posición, Proximidad, Precisión, Pulsado y Proclamación.
- **Verbo:** **arrastrar** y **ajustar en la sala**. Cada P se cumple **haciéndola en la escena**:
  - **Posición:** girar el tubo para que quede abajo y poner al equipo del lado del detector en lateral.
  - **Proximidad:** acercar el detector al paciente.
  - **Precisión:** colimar.
  - **Pulsado:** elegirlo en la consola.
  - **Proclamación:** mantener presionado "¡DISPARO!".

  La lista se marca sola cuando la sala está bien.
- **Casos:** AP y lateral, IMC alto, columna lateral, y si hay personal sin EPP.
- **Errores:**
  - `SZ_TUBE_SIDE_EXPOSURE`
  - `SZ_TUBE_ABOVE`
  - `SZ_DETECTOR_FAR`
  - `SZ_PERIMETER_BREACH`
  - `SZ_SILENT_SHOT`
- **Fuera:** los botones numerados del 1 al 5 y el error de "orden" (en clínica se verifican los cinco puntos, no hay una secuencia que memorizar, salvo que la proclamación va justo antes del pedal).

### Módulo 3. Anatomía del equipo y cinemática

#### M3 MG1 · «Arquitecto del Haz»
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
- **Etapas:**
  1. **¿Láser o reparos óseos?** Decisión según la articulación (rodilla y tobillo con láser; cadera con reparos), con su costo en disparos.
  2. **Lateral condilar verdadera:** rotar la **pierna**, no el arco, hasta que los cóndilos se superpongan **en la imagen**.
  3. **Desplazamiento oculto:** solo se ve en el plano lateral. Aprobar con una sola vista es error.
- **Errores:**
  - `KL_BLIND_SHOT`
  - `KL_LASER_ON_HIP`
  - `KL_MOVED_WHOLE_ARC`
  - `KL_SINGLE_PLANE`

#### M4 MG3 · «Mortaja y Barrido 3D»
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
- **Etapas:**
  1. **Grashey:** angular el arco hasta que la interlínea glenohumeral se abra en la imagen.
  2. **Tornillo del calcar:** rotar el húmero; en algún ángulo el tornillo asoma y hay que detenerse y tocarlo.
  3. **Lateral de codo:** flexionar el codo del paciente en vez de rotar el arco contra la mesa (se ve la colisión).
- **Errores:**
  - `SE_FALSE_AP_SHOULDER`
  - `SE_CALCAR_BREACH_MISSED`
  - `SE_ELBOW_GANTRY_COLLISION`

#### M5 MG2 · «Muñeca y Manos Fuera del Haz» (con las correcciones de la sección 2)
- **Etapas:**
  1. **Radio distal con placa volar:** elegir la vista para cada pregunta (PA inclinada ~11° o lateral inclinada ~22° para lo articular; tangencial dorsal para los tornillos dorsales; oblicuas a 45° para la radiocubital distal) y **tocar** el tornillo problemático en la imagen.
  2. **Escafoides:** desviación cubital con extensión.
  3. **Mini arco:** elegir la configuración vertical, ubicarse del lado del detector, manos fuera del haz con pinza larga y nada de guante plomado en el haz.
- **Errores:**
  - `WM_DORSAL_SCREW_MISSED`
  - `WM_DRUJ_SCREW_MISSED`
  - `WM_WRONG_VIEW`
  - `WM_HAND_IN_BEAM`
  - `WM_LEAD_GLOVE_IN_BEAM`

#### M5 MG3 · «Desafío Espinal»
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

## 5. Arquitectura técnica

- **Escena única `Simulador`.** El cargador lee `step=` (de `m1_s1` a `m5_s3`) y arma el minijuego. Se ignora el parámetro `scene=`.
  - Mientras dura la migración, un paso sin versión nueva se envía a su escena antigua.
- **Estructura de carpetas:**
  - `Assets/Simulador/Nucleo`: clase base, puntaje, errores, tutor y contrato.
  - `Assets/Simulador/Kit`: K1 a K6.
  - `Assets/Simulador/Juegos/M1..M5`: cada juego en un archivo de lógica pura (probable con pruebas de EditMode) y uno de vista.
- **Interfaz:** uGUI con TextMeshPro, construida en código como hoy. Es más fácil de revisar y versionar que un prefab.
- **Lógica separada de la vista:** las reglas de cada caso (¿esta imagen es diagnóstica?, ¿este tornillo invade?) viven en clases sin `MonoBehaviour`. Se cubren con pruebas de EditMode, que hoy no existen.
- **Casos:** los 15 bancos del servidor se reescriben con los datos que piden las fichas de la sección 4, más la referencia experta (disparos y dosis) de cada caso. Mantienen `reviewStatus: pendiente_revision_clinica`.
- **Rendimiento:** sin 3D, la memoria y el tiempo de carga deberían bajar mucho. Se vuelve a medir con `npm run profile:webgl`.

## 6. Plan de construcción (una rama por etapa; cada una se compila, se construye en WebGL y se prueba en el navegador)

| Etapa | Contenido | Resultado visible | Estado |
|---|---|---|---|
| **F0** | Escena única, cargador por paso con respaldo a las escenas antiguas, núcleo, K2, K5 y K6 | La plataforma abre el simulador nuevo sin romper nada | ✅ Completada |
| **F1** | K1 (monitor) y **M1 MG2 Control del Haz**: primera rebanada vertical | **Punto de control con el usuario:** se juega y se ajusta el tono antes de seguir | ✅ Completada |
| **F2** | K3 (sala) más M1 MG1, M2 MG1 y M2 MG3 | Los juegos de dispersión y distancia | ✅ Completada |
| **F3** | K4 (dictado) más M1 MG3 y M3 MG3 | Los juegos de comunicación y cinemática | ✅ Completada |
| **F4** | M2 MG2, M3 MG1, M3 MG2, M4 MG1 a MG3 y M5 MG1 a MG3 | Los juegos de lectura de imagen | ✅ Completada |
| **F5** | Bancos nuevos en el servidor, E2E, borrado de lo antiguo y DOCUMENTATION | Migración cerrada | ✅ Completada |

## 7. Lo que necesita al equipo clínico

1. Validar las correcciones de la sección 2 y los puntos marcados "por confirmar".
2. Revisar las imágenes procedimentales (cóndilos, platillos, tornillos) a partir de F1.
3. Revisar los 90 casos nuevos (6 por fase × 15), igual que los bancos actuales.

---

## 8. Cierre de la migración: de dónde venimos y cómo terminamos

| Aspecto | De dónde venimos (legado 3D) | Cómo terminamos (Simulador 2D único) |
|---|---|---|
| **Escenas en Unity** | 5 escenas 3D (`Modulo01`–`Modulo05`) con `WebSceneRouter` y `CArmRig` | 1 sola escena 2D (`Simulador.unity`) en `EditorBuildSettings`; `Assets/Legado/` y `WebSceneRouter.cs` eliminados |
| **Interfaz y arquitectura** | `CArmUIController` (2.255 líneas), `CArmSceneSetupWizard` (1.881), `ModuleSceneHudController` y 4 binders mezclando lógica y UI | Núcleo (`Cascaron`, `JuegoBase`, `RegistroDeJuegos`) + 6 kits (`K1`–`K6`: monitor táctil 256×256, dosímetro con Geiger, sala 2D, dictado en bucle cerrado, Dra. Nova y cierre) + 15 vistas ligeras |
| **Diseño de los 15 juegos** | 12 de 15 juegos basados en formularios; metas impresas y escenas 3D estáticas | 15 minijuegos interactivos guiados por imagen, sala vista desde arriba y dictado cerrado; las metas solo aparecen al 3.er error (tutor) |
| **Datos clínicos** | Cifras sin fuente o erróneas (`25x` en lateral, `10x` en mini arco, código universal de colores de frenos, `8-DoF`/`CLIK`) | Corregidos según la sección 2 (`leyendaFrenos` por fabricante en `m3_s3`, Cha 2020 en `m2_s2`, Yeo 2014 en `m1_s3`, sin `8-DoF` ni porcentajes por marca) |
| **Pruebas y contrato web** | Sin pruebas de EditMode sobre las reglas de juego | **47/47** pruebas EditMode (`ArcoC.Simulador.Pruebas`), **74/74** pruebas unitarias en Node, `lint` limpio y **14/14** pruebas E2E contra el build WebGL real |
