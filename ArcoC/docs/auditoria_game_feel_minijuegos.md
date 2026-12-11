# Auditoría de game feel y game juice: minijuegos del simulador Arco en C

**Fecha:** 2026-12-02
**Alcance:** los 15 minijuegos del simulador WebGL (`Simulador_ArcoEnC_M01`), contrastados con los guiones (`docs/guiones/`) y los videos de los módulos 1 a 4.
**Tipo:** solo evaluación. Este documento no cambia código.

> **Estado al 2026-12-11:** este documento describe el simulador anterior (legado 3D), que se borró en F5 (commit `04060e0`, 2026-12-02). Sus enlaces al código apuntan al último commit que lo tenía (`644546f`). Lo que propone se hizo en el rediseño, y la sección 10.2 de [rediseno_minijuegos.md](rediseno_minijuegos.md) revisa cada punto. E1–E6, S1–S3, R1–R4 y P0–P4 están hechos, y R5 quedó aceptable. De las propuestas por juego faltan cuatro vistas. Siguen pendientes P5 (la voz de la Dra. Nova), la línea de base de «Cómo medir» y la revisión clínica.

---

## 1. Marco: qué es buen juice en un juego para aprender

En un juego de acción, el juice existe para que se sienta bien. En un juego para aprender tiene una segunda tarea que importa más: **llevar la información clínica al cuerpo del estudiante**. De la literatura y de la práctica salen seis reglas:

1. **El juice tiene que decir algo.**
   - Hicks et al. (CHI PLAY 2019) definen el juice como "embellecimientos": elementos que repiten información que ya está presente. Repetir información útil (la dosis, la calidad de la imagen) refuerza el aprendizaje. Repetir el puntaje no enseña nada.
   - Principio de coherencia de Mayer: lo decorativo compite por la atención con lo que hay que aprender.
2. **La dosis justa de juice.**
   - Kao (2020) comparó cuatro niveles de juice (ninguno, medio, alto y extremo) en el mismo juego. Según trabajos posteriores que lo citan, tanto "ninguno" como "extremo" empeoraron la experiencia.
   - Kao et al. (CHI 2024) encontraron que la respuesta que **depende del éxito del jugador** motiva más que amplificar los efectos.
   - Conclusión: menos confeti y más consecuencias.
3. **La metáfora física** (Swink, *Game Feel*). El control tiene que mover algo que se parezca a lo real.
   - Mover el deslizador de distancia debería alejar a una persona del haz, no solo cambiar un número.
4. **Integración intrínseca** (Habgood y Ainsworth, 2011). Se aprende más cuando el contenido **es** la mecánica central y no un cuestionario pegado al juego.
   - En fluoroscopía, la mecánica central es **leer la imagen y pagar dosis por cada disparo**.
5. **Recuperar, no reconocer** (efecto de prueba, Roediger y Karpicke). Si la respuesta está escrita en la pantalla, el estudiante no recupera nada de memoria y no aprende.
6. **Retroalimentación elaborada e inmediata.** Decir "incorrecto" enseña poco. Decir "por qué" enseña más. **Mostrar la consecuencia** enseña más que decirla.

Lo que esto significa para el diseño:

> **Una acción, una consecuencia visible, un costo que importa.** Cada mecánica debe ser simple (arrastrar, sostener, señalar), y cada respuesta del juego debe mostrar el fenómeno clínico: la imagen, la dispersión o la dosis.

## 2. Qué prometen los guiones y los videos

- **Lenguaje visual.** Quirófano oscuro con luz cian. Tarjetas holográficas, diagramas limpios sobre fondo claro y subtítulos que aparecen palabra por palabra. Infografías con barras de dosis (por ejemplo, "Normal 1x / Zoom 2x").
  - El HUD cian de los juegos es coherente con esto.
- **Promesas explícitas de los guiones:**
  - "simulación de partículas de dispersión Compton en tiempo real" (M2 MG3)
  - "mapa térmico" con la asimetría de 25x del lado del tubo
  - "arrastrar/reubicar a los avatares"
  - "detectar mandiles dañados" con el ojo clínico
  - "rotar suavemente el húmero en pantalla"
  - "señalar el tornillo" en los cortes 3D
- **Los videos ya enseñan con imágenes** (el diagrama 80/20/2, la zona controlada de 2 m, las barras "Dosis en piel"). Los juegos, en cambio, vuelven a texto, botones y deslizadores.
  - **Esa caída de lo visual a lo textual es el principal problema de game feel.**

## 3. Diagnóstico general (sincero)

El módulo 1 (Protocolo Cero, Beam Master, Comando Isocentro) tiene escena 3D, mapa de calor, temperatura del ánodo y un constructor de órdenes con trampas. Es el más vivo.

Los 12 minijuegos de los módulos 2 a 5 son, en la práctica, **formularios clínicos**: un panel con botones, interruptores y deslizadores, un botón "CONFIRMAR" y una tarjeta de texto de la Dra. Nova. Funcionan, puntúan bien y registran los errores. Pero se sienten planos por seis motivos de fondo:

### 3.1 El monitor de fluoroscopía no responde a lo que hace el estudiante

- En los módulos 2 a 5, el monitor solo destella al disparar ([ModuleSceneHudController.cs:613](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/UI/ModuleSceneHudController.cs#L613)). La escena 3D no se mueve con ninguna decisión: ningún minijuego de esos módulos mueve un objeto de la escena.
- La anatomía mostrada muchas veces no corresponde al caso ([ModuleSceneHudController.cs:340](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/UI/ModuleSceneHudController.cs#L340)):
  - Rodilla y tobillo (M4 MG2 y MG3) muestran **fémur**.
  - Columna (M5 MG3) muestra **pelvis**.
  - Muñeca (M5 MG2) muestra **hombro**.
  - Los módulos 2 y 3 muestran siempre fémur.
- En el oficio real, **la imagen es la retroalimentación**. Aquí la reemplaza un número: "Desviación condilar: +4° (Meta ±3°)" ([Module04HudBinder.cs:171](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/UI/Binders/Module04HudBinder.cs#L171)). El estudiante nunca aprende a ver el doble contorno de los cóndilos.

### 3.2 La respuesta está impresa en el control

- Los rótulos de los deslizadores muestran el valor correcto: "(Meta 45°)", "(Mín 30 cm)", "(~15° ideal)", "(rango 30°-45°)", "(Meta 11°-15°)", "(Meta 20°-30°)", "(Meta 30°)", "(Meta <=45%)", "(Meta 90°)".
  - Están en [Module04HudBinder.cs](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/UI/Binders/Module04HudBinder.cs) y [Module05HudBinder.cs](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/UI/Binders/Module05HudBinder.cs).
- En Beam Master, el kVp aparece en verde con "[META: 65-75 kVp]" ([CArmUIController.cs:514](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/UI/CArmUIController.cs#L514), [:1407](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/UI/CArmUIController.cs#L1407)).
- La tarea queda reducida a "lleva la barra al número que dice la etiqueta". No hay que recordar nada.
  - Es el cambio de **mayor impacto y menor costo** de toda la auditoría.

### 3.3 Los hallazgos se entregan escritos

- **M5 MG2:** el juego escribe "Un tornillo distal protruye 2 mm por dorsal…" ([M05_MG2_WristMiniCArmSafety.cs:135](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/Minigames/Module05/M05_MG2_WristMiniCArmSafety.cs#L135)) y luego pregunta si hay un tornillo dorsal.
- **M2 MG2:** el botón "Escanear" responde con el texto "GRIETAS EN PLOMO".
- **M3 MG3:** muestra "Imagen: {desplazamiento}" en texto.
- En los tres se evalúa la **comprensión lectora**. La habilidad perceptiva que prometen los guiones ("ojo clínico", "señalar el tornillo") no se ejercita.

### 3.4 Los interruptores dicen cuál es la acción correcta

- Ejemplos: "Gafas Plomadas puestas", "Manos fuera del haz primario", "EPP Plomado Completo en Todo el Equipo", "Activar Biofeedback Activo", "Verificar tubo emisor debajo de la mesa".
- La estrategia ganadora es **encender todo**. Hay pocos distractores plausibles (el "guante plomado en el haz" es una excepción bien lograda).
- Las parejas binarias suelen delatarse por la redacción: "Centrar a Ojo" contra "Centrar con Cruz Láser".

### 3.5 El juice actual celebra el puntaje, no la clínica

- [HudJuice.cs](../../Simulador_ArcoEnC_M01/Assets/Plataforma/UI/HudJuice.cs) está bien hecho: usa un grupo fijo de objetos, no genera basura en memoria, dura menos de un segundo y tiene curvas de animación correctas. Pero todo lo que comunica es el puntaje:
  - "+30" con partículas verdes al acertar
  - "-10" con borde rojo y sacudida al fallar
  - confeti al terminar la fase
- Un error de dosis al cristalino y uno de rótulo de componente se ven y suenan igual.
- La validación llega al pulsar "CONFIRMAR" y revela **un error a la vez**, en un orden fijo (por ejemplo, [M02_MG3_ScatterZone5P.cs:138](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/Minigames/Module02/M02_MG3_ScatterZone5P.cs#L138)). El estudiante aprende a probar hasta acertar, cada intento le cuesta 10 puntos y al tercero llega el tutor.
- El audio son tonos sintetizados. No se oye el pitido de exposición largo (la señal real del quirófano), no hay un contador de dosis audible y la Dra. Nova no tiene voz, aunque los videos ya la producen con ElevenLabs y HeyGen.

### 3.6 Hay incoherencias con los videos

- **Protocolo 5-P.** El video y el guion (M2 V3) dicen: Posición, Proximidad, Precisión, Pulsado, Proclamación. El juego dice: "1.Posición, 2.Parámet., 3.Colimac., 4.Perímetro, 5.Protecc.", y el "¡DISPARO!" va aparte ([Module02HudBinder.cs:317](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/UI/Binders/Module02HudBinder.cs#L317)).
  - Además, los botones van numerados del 1 al 5 en orden, así que el "orden del checklist" que se evalúa ya está resuelto.
- **Presentador.** El video M3 V3 lo presenta otro médico, no la Dra. Nova. En el juego toda la guía es de la Dra. Nova. Conviene decidir si eso es intencional.

## 4. Errores concretos (corregir aunque no se haga nada más)

| # | Dónde | Problema | Consecuencia |
|---|---|---|---|
| E1 | [BeamMasterController.cs:464](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/Minigames/BeamMaster/BeamMasterController.cs#L464) y [:357](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/Minigames/BeamMaster/BeamMasterController.cs#L357) | Los textos del tutor y de éxito están fijos por posición ("Caso 2/3: Diáfisis de Fémur, 75-85 kVp"). El banco `m1_s2` sortea 3 de 6 casos sin grupos. | En la mayoría de las partidas el tutor da rangos **equivocados**. Ejemplo: el fémur del niño de 10 años es 60-70 kVp y el tutor dice 75-85. Además contradice la META que muestra la pantalla. |
| E2 | [BeamMasterController.cs:203](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/Minigames/BeamMaster/BeamMasterController.cs#L203) y `SetCollimation` / `SetStepBackDistance` | Da puntos por tocar el control (colimar ≥ 60 %, "1 Paso Atrás"). Al empezar cada caso los vuelve a dar si el control quedó activo. | Premia manipular, no decidir. Hay puntos gratis en los casos 2 y 3. |
| E3 | [BeamMasterController.cs:370](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/Minigames/BeamMaster/BeamMasterController.cs#L370) | En la rama del tutor (tercer fallo) no se llama a `RecordError`. Los demás minijuegos sí lo hacen. | El tercer error no queda en el registro, ni en la analítica por caso ni en la penalización. |
| E4 | [ModuleSceneHudController.cs:340](https://github.com/osbaho/elearning-api/blob/644546fcc961083050443912b1194d519aaa8246/Simulador_ArcoEnC_M01/Assets/Legado/Scripts/UI/ModuleSceneHudController.cs#L340) | Anatomía equivocada en el monitor: rodilla y tobillo muestran fémur, columna muestra pelvis, muñeca muestra hombro. | La imagen contradice el caso clínico. |
| E5 | Binders (por ejemplo, el botón "Pedal" de M2 MG3) | `TriggerFluoroPulseVisual()` se llama **antes** de validar. | El monitor "dispara" aunque el disparo se bloquee por un error. La respuesta visual miente. |
| E6 | M2 MG3 | La nomenclatura del 5-P no coincide con el video y el orden viene numerado. | Se enseñan dos versiones del protocolo. |

## 5. Tres sistemas comunes de alto impacto (se construyen una vez y sirven a los 15)

En vez de pulir minijuego por minijuego, conviene construir tres piezas reutilizables. Cada una es una mecánica simple con mucha carga de aprendizaje.

### S1. Monitor que responde (imagen fluoroscópica procedimental 2D)

- **Qué es:** un componente de interfaz que dibuja una "radioscopia" en escala de grises a partir de sprites y un shader sencillo. Sus parámetros:
  - **Ruido**, que crece cuando baja el mA.
  - **Contraste o lavado**, según qué tan lejos esté el kVp del adecuado.
  - **Obturadores de colimación**, que ya existen.
  - **Doble contorno**, cuyo desplazamiento crece con el error de rotación o de paralelaje.
  - **Capas de implantes** (tornillos) que se pueden señalar con clic o toque.
  - **Brillo que "bombea"** cuando hay metal en el control automático de brillo (ABC).
- **Dónde lo usa:** Beam Master, M3 MG1 y MG2, M4 MG2 y MG3, M5 MG1, MG2 y MG3.
- **Qué gana:** el estudiante **lee la imagen** en vez de un número. El acierto se ve porque la imagen queda nítida, sin doble contorno y con la articulación despejada. Eso es juice que depende del éxito y que enseña.

### S2. La dosis como recurso visible y audible

- **Contador personal de mSv** siempre a la vista. Cada disparo suma dosis con una animación corta.
- **Clics tipo Geiger** cuya frecuencia sigue la tasa de dosis: el estudiante "oye" el modo continuo frente al pulsado y la ley 1/d².
- **Pedal sostenido:** mantener presionado dispara, con el pitido real de exposición mientras dure. El tiempo de pedal se convierte en dosis. Así el principio ALARA pasa a ser una mecánica, no un rótulo.
- **Presupuesto de disparos** ("≤ 6 disparos", como ya tiene M3 MG3) en todos los minijuegos de imagen, con un cierre que compare con el experto: "tu dosis: 0,42 mSv · referencia: 0,18 mSv · disparos: 7 frente a 3".

### S3. Sala vista desde arriba con fichas arrastrables

- Plano 2D del quirófano con fichas del equipo (cirujano, ayudante, instrumentador, circulante), la mesa y el arco.
- Superpuesto, un **mapa de calor de la dispersión**: el 25x del lado del tubo y el círculo de 2 m.
- Al arrastrar una ficha cambia en vivo su tasa de dosis. Al disparar, las partículas de dispersión "pegan" en quien quedó mal ubicado: el error se ve antes de que lo explique la Dra. Nova.
- **Dónde lo usa:** M2 MG1, M2 MG3, M4 MG1 (lado del intensificador en la axial), M5 MG3 (giro de cabeza y manos) y la escena de colisiones de M3 MG3.

### Reglas transversales (bajo costo)

- **R1. Quitar las metas de los controles.** La meta aparece **solo** cuando el tutor se activa (tercer error): es un andamiaje que se retira.
- **R2. Rótulos neutros y distractores plausibles.** "Gafas: con protección lateral / sin protección lateral / no usar". Que la decisión dependa del caso (por ejemplo, la tracción de hombros "si aplica").
- **R3. Validar todo a la vez al confirmar** y mostrar todos los errores juntos en una sola tarjeta de consecuencias, en vez de revelarlos de uno en uno.
- **R4. El error muestra la consecuencia primero y el texto después:** la imagen inservible, la dispersión golpeando al ayudante o la dosis subiendo en rojo. Luego, una línea de la Dra. Nova con el porqué, con su voz si se produce.
- **R5. Separar el juice de puntaje del juice clínico.** Conservar el "+30" pero en pequeño. El momento grande es la imagen correcta.

## 6. Auditoría minijuego por minijuego

| Fase | Mecánica actual | Qué la hace plana | Propuesta (simple y de alto impacto) |
|---|---|---|---|
| **M1 MG1 Protocolo Cero** | Rotular 5 componentes en 3D, invertir el arco, verificar el EPP | Es el más vivo. La fase de EPP es una lista de verificación. | Al disparar con el tubo arriba, mostrar la nube de dispersión hacia la cara del equipo (S3). Tocar el EPP sobre la silueta del operador, no en una lista. |
| **M1 MG2 Beam Master** | Deslizadores de kVp, mA y colimación más "1 Paso Atrás"; dispara y evalúa | META escrita (R1). Puntos por tocar (E2). Textos del tutor equivocados (E1). | S1: la imagen dice si falta penetración (blanca, sin hueso), si hay ruido (granulada) o si está lavada. S2: el ánodo y la dosis como recursos. La regla aprendida ("más denso, más kVp") se recupera en lugar de leerse. |
| **M1 MG3 Comando Isocentro** | Construir la orden (movimiento + dirección + magnitud) con 6 opciones por columna, incluidas trampas | Buen diseño: es recuperación real. Falta ver el resultado de la orden. | Animar el arco según la orden emitida, aunque esté mal ("un pelo hacia mí" lo mueve poco y al azar). La imagen se centra o no (S1). |
| **M2 MG1 Centinela Dosimétrico** | Botones continuo/pulsado, deslizador de distancia, interruptor de biofeedback y CONFIRMAR | La presión del tiempo real es buena. Pero el semáforo es una línea de texto, y la distancia es un número con "Factor x". | S3 y S2: arrastrar al ayudante en la sala; la tasa en µSv/h baja en vivo, el Geiger se calma y el semáforo es un medidor grande. Sin CONFIRMAR: el caso se supera al mantener la tasa bajo el límite durante N segundos con el ayudante aún al alcance del campo. Así el 1/d² se siente. |
| **M2 MG2 Escáner de Blindaje** | Escanear (el texto revela la grieta) y elegir percha, silla o descarte; interruptores de EPP gestacional; manta DRF con dos botones | Hallazgo escrito. Interruptores que nombran la respuesta. | El escaneo muestra la **radiografía del delantal**; el estudiante detecta y toca la grieta (en algunos casos sutil). Arrastrar el dosímetro fetal sobre una silueta: sobre el delantal o debajo, en el abdomen. Arrastrar la manta DRF sobre una imagen con la zona de interés (ROI) marcada: si la tapa, la imagen se vuelve blanca. |
| **M2 MG3 Zona Segura 5-P** | Botones de lado, interruptores de perímetro y tubo, 5 botones numerados, "¡DISPARO!" y pedal | Nomenclatura distinta al video (E6). El orden viene resuelto. Los errores se revelan de a uno. | S3 completo, que es lo que el guion promete: arrastrar fichas, mapa térmico 25x y círculo de 2 m. Checklist con los nombres del video y **sin números**, en orden aleatorio, para que el orden sea la decisión. "¡DISPARO!" con la voz grabada de la Dra. Nova. Al pisar el pedal, la dispersión muestra a quién alcanza. |
| **M3 MG1 Arquitecto del Haz** | Elegir II o FPD; iris con obturadores; pulso o pedal sostenido; medir sobre la última imagen retenida (LIH); subir o bajar 4 cm | Comparar receptores es perceptivo (bien). La altura en pasos de ±4 cm no se ve en la imagen. | Mostrar el clavo con distorsión en corsé frente al recto (S1). Al rotar a 90° en un arco no isocéntrico, el hueso sale del cuadro y se ve; el estudiante lo recentra. El pedal sostenido cuesta dosis visible (S2). |
| **M3 MG2 Maestro de Consola** | Botón de baja dosis por marca, Modo Cine, zoom, SSD, Metal Mode, rejilla y pps | Interruptores con nombre de respuesta. El ABC no se ve. | Consolas con aspecto de cada marca (sin logotipos reales). Separador metálico en la imagen: el brillo "bombea" y la dosis sube (S1 y S2) hasta colimar o activar Metal Mode. En pediatría, la rejilla puesta duplica el contador de dosis a la vista. |
| **M3 MG3 Navegador 8-DoF** | 4 palancas por color; recto o rodear; angulación; 3 órdenes con presupuesto de 6 disparos | Elegir color es puro recuerdo (bien), pero sin el arco a la vista. | Un esquema del arco con las palancas en su lugar: al liberar la incorrecta se mueve el eje equivocado y choca (animación de colisión con el campo estéril). En la misión de manos: dedos en la imagen que salen del cono al angular (S1). |
| **M4 MG1 Estación Cadera** | Deslizadores de ángulo, tubo y SSD; lado del equipo; inclinación axial; decidir la TAD con los números AP y lateral | "(Meta 45°)", "(Mín 30 cm)", "(~15° ideal)". La TAD es buena recuperación (sumar y comparar con 25 mm). | Vista superior de la mesa de tracción con postes: con el ángulo equivocado, el arco choca (S3). Quitar las metas (R1). En la TAD, mostrar el tornillo en AP y lateral y que el estudiante mida o juzgue sobre la imagen (S1). |
| **M4 MG2 Ortogonalidad y Láser** | Láser contra ojo; cadera obesa; rotar extremidad ±4° con lectura "Meta ±3°"; AP y lateral; aprobar | El ángulo es un número verde o ámbar. | S1: los cóndilos con doble contorno que se superponen al rotar la pierna. El estudiante decide cuándo es lateral verdadera **mirando**. El desplazamiento oculto solo se ve en el plano lateral. |
| **M4 MG3 Mortaja y 3D** | Interruptor de láser; deslizador de rotación; interruptor de despeje; 2D contra 3D; tres botones de tornillo | Los botones nombran las articulaciones posibles. | Al rotar 15-20°, se abre el espacio claro de la mortaja en la imagen. Cortes MPR que se recorren con un deslizador y **tocar el tornillo** que invade. |
| **M5 MG1 Hombro y Codo** | Deslizador "rango 30°-45°"; rotar el húmero; aprobar o señalar; flexionar codo contra rotar arco | Meta escrita. La rotación del húmero no muestra nada. | La interlínea glenohumeral se abre al acercarse a Grashey (S1). Al rotar el húmero, el tornillo del calcar asoma en algún ángulo y hay que detenerse y señalarlo. Codo: animación de colisión si se rota el gantry contra la mesa. |
| **M5 MG2 Muñeca y Mini C-Arm** | Inclinación y oblicua con meta; **hallazgo escrito**; interruptores DRUJ/EPL; escafoides; mesa y EPP; pinzas | El hallazgo es texto. | Vistas tangencial y oblicua dibujadas: tocar el tornillo dorsal y el que entra en la DRUJ (o confirmar que no hay). Mano sobre el detector: el contador de dosis de la mano se multiplica por 10 a la vista (S2). Las pinzas por longitud son una buena decisión basada en datos: conservarlas. |
| **M5 MG3 Desafío Espinal 3D** | Deslizador de paralelaje; interruptores de gafas, manos y tracción; giro de cabeza "Meta 90°"; aprobar o revisar | La pelvis se muestra en lugar de la columna (E4). Las metas están escritas. | Doble contorno de los platillos que se cierra al centrar la vértebra (S1). El giro de cabeza **en el momento del disparo**: el estudiante lo sostiene mientras pisa el pedal (S2). Cortes axiales para tocar el tornillo que rompe la cortical medial. |

## 7. Lo que ya está bien (no tocar)

- **Bancos de 6 casos con datos que cambian la respuesta**, sorteo en el servidor, códigos de error por caso y analítica por caso. Es una base excelente para medir si los cambios mejoran el aprendizaje.
- **Tutor al tercer error con lectura obligatoria** y puntaje con deuda (un error temprano sí cuesta).
- **Presión en tiempo real** de M2 MG1 y **presupuesto de disparos** de M3 MG3: son las semillas de S2.
- **Constructor de órdenes** de Comando Isocentro, con trampas coloquiales: es recuperación auténtica.
- **HudJuice:** rendimiento correcto, curvas de animación, nada se crea ni se destruye por evento. Se reutiliza para el juice clínico.
- **Coherencia visual cian** con los videos.

## 8. Plan priorizado

| Prioridad | Trabajo | Esfuerzo estimado | Impacto en aprendizaje |
|---|---|---|---|
| **P0** | Errores E1 a E6 | 1 a 2 días | Corrige información equivocada |
| **P1** | R1 (quitar metas), R2 (rótulos neutros y distractores), R3 (todos los errores juntos), R4 (texto de consecuencia) | 2 a 4 días | Alto: convierte el reconocimiento en recuperación |
| **P2** | S2: dosis visible y audible, pedal sostenido, cierre comparado con el experto | 3 a 5 días | Alto: ALARA pasa a ser mecánica |
| **P3** | S1: monitor que responde, aplicado primero a Beam Master, M4 MG2 y M5 MG3 | 1 a 2 semanas | Muy alto: entrena la lectura de imagen, que es el núcleo del oficio |
| **P4** | S3: sala vista desde arriba, aplicada a M2 MG1, M2 MG3 y M4 MG1 | 1 semana | Alto: cumple lo que prometen los guiones |
| **P5** | Voz de la Dra. Nova en las líneas clave (ElevenLabs, como los videos) | 2 a 3 días más producción | Medio: presencia y coherencia con los videos |

**Cómo medir:** antes y después de cada prioridad, comparar en la analítica por caso los errores por código, la proporción de partidas que llegan al tutor y el tiempo hasta el primer acierto. Si P1 funciona, los errores en el **primer** intento deberían subir un poco (se acabaron las pistas) y la nota del examen final debería subir.

**Revisión clínica:** las imágenes procedimentales de S1 (cóndilos, platillos, tornillos) necesitan la validación del equipo clínico, igual que los bancos de casos.

---

### Fuentes

- Hicks, Gerling, Dickinson y Vanden Abeele (2019). *Juicy Game Design: Understanding the Impact of Visual Embellishments on Player Experience*. CHI PLAY. https://bibtex.github.io/CHI-PLAY-2019-HicksGDA.html
- Kao (2020). *The effects of juiciness in an action RPG*. Entertainment Computing. https://www.x-mol.com/paper/1307980428882448384. El resultado "ni nada ni extremo" se toma de citas secundarias: https://arxiv.org/pdf/2208.06155
- Kao, Ballou, Gerling, Breitsohl y Deterding (2024). *How does juicy game feedback motivate?* CHI. https://spiral.imperial.ac.uk/entities/publication/253c32f5-d124-4a23-88b5-9aaaf114608d
- Wouters, van Nimwegen, van Oostendorp y van der Spek (2013). Metaanálisis de efectos cognitivos y motivacionales de los juegos serios. https://research-portal.uu.nl/en/publications/a-meta-analysis-of-the-cognitive-and-motivational-effects-of-seri/
- Referencias clásicas, sin consulta en línea en esta auditoría:
  - Swink, *Game Feel* (2008).
  - Jonasson y Purho, *Juice it or lose it* (2012).
  - Habgood y Ainsworth (2011), sobre integración intrínseca.
  - Roediger y Karpicke (2006), sobre el efecto de prueba.
  - Mayer, principio de coherencia.
