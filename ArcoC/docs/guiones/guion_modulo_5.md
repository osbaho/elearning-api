# GUIONES DE PRODUCCIÓN HEYGEN VIDEO AGENT — MÓDULO 5: MIEMBRO SUPERIOR, COLUMNA Y CIERRE DEL CURSO

> **Configuración Global para HeyGen Video Agent:**
> * **Formato y relación de aspecto:** `16:9` horizontal (Full HD 1080p).
> * **Presentadora única (A-Roll):** **Dra. Nova** (*Custom Avatar* ya configurado en HeyGen), narrando y demostrando en solitario para máxima estabilidad en una sola generación.
> * **Público objetivo:** Todo el personal de quirófano (instrumentadores quirúrgicos, auxiliares de enfermería, tecnólogos en radiología, residentes y cirujanos ortopédicos). Claridad total en maniobras prácticas y alertas de bioseguridad.
> * **Regla de siglas en inglés:** Toda sigla o expresión en inglés se desarrolla primero en inglés y se explica enseguida en español antes de continuar.
> * **Visuales (B-Roll y Gráficos):** Imágenes y clips de archivo **libres de derechos de autor** (quirófano ortopédico, cirugía de mano/hombro/columna) junto a animaciones limpias 2D/3D y *lower-thirds* en español. Paleta institucional: azul marino oscuro, cian médico, acentos ámbar/rojo para alertas y dorado para el cierre final.
> * **Duración objetivo:** ~3:15 a 3:25 minutos por video (~465–505 palabras de locución).

---

## Mapa del Módulo 5 (3 Videos + 3 Minijuegos)

| Paso | Tipo | Título | Duración aprox. | Minijuego vinculado / Mecánica clave |
| :--- | :--- | :--- | :--- | :--- |
| `m5_v1` | Video 1 | Hombro, Húmero y Codo: Posicionar al Paciente sin Chocar | 3:15 min | Prepara para `m5_s1` (**Hombro y Codo Ortogonal**) |
| `m5_s1` | Minijuego 1 | Hombro y Codo Ortogonal (`M05_MG1_ShoulderElbowViews`) | — | Silla de playa, AP de Grashey, calcar y codo flexionado a 90° |
| `m5_v2` | Video 2 | Radio Distal, Escafoides y la Trampa del Mini C-Arm | 3:20 min | Prepara para `m5_s2` (**Muñeca y Manos Fuera del Haz**) |
| `m5_s2` | Minijuego 2 | Muñeca y Manos Fuera del Haz (`M05_MG2_WristMiniCArmSafety`) | — | Oblicuas DRUJ/EPL, escafoides, Mini C-Arm y pinzas largas |
| `m5_v3` | Video 3 | Columna Vertebral, Paralelaje, Dosimetría Espinal y Cierre | 3:25 min | Prepara para `m5_s3` (**Desafío Espinal 3D**) + Examen Final |
| `m5_s3` | Minijuego 3 | Desafío Espinal 3D (`M05_MG3_SpineParallax3D`) | — | Paralelaje central, giro cefálico y control 3D de pedículos |

---

# VIDEO 1 (`m5_v1`): Hombro, Húmero y Codo: Posicionar al Paciente sin Chocar
* **Archivo destino:** `M05_V01_Hombro_Codo.mp4`
* **Duración estimada:** ~3:15 minutos (~470 palabras)
* **Objetivo pedagógico:** Explicar el reto dosimétrico cercano al tórax, el montaje en silla de playa (*Beach Chair*) con proyección AP verdadera de Grashey y vista en "Y" escapular para controlar tornillos calcar en húmero proximal (AO Estación 1), y la maniobra ortodoxa de flexionar el codo a 90° en mesa auxiliar en lugar de rotar la máquina.
* **Siglas y términos en inglés explicados:** `Beach Chair`, `True AP`.
* **Versión provisional (2026-12-14):** mientras no se produzca este video en HeyGen, la plataforma usa uno provisional sin presentadora (animaciones y voz sintética). Su guion está en [`provisionales/guion_m5_v1_provisional.md`](provisionales/guion_m5_v1_provisional.md); este prompt queda como el de producción. Antes de producirlo, conviene aplicarle las precisiones de ese guion (geometría de la escápula, por qué rotar para el calcar).

## Prompt Maestro Listo para Copiar y Pegar en HeyGen Video Agent

```text
INSTRUCCIONES PARA HEYGEN VIDEO AGENT:
Crea un video educativo médico completo en español, en formato horizontal 16:9, de aproximadamente 3 minutos y 15 segundos.
Presentadora única: usa mi Custom Avatar "Dra. Nova" en planos medios con tono elegante, técnico pero muy accesible para instrumentadores quirúrgicos, auxiliares de enfermería, tecnólogos y cirujanos.
Estilo visual: quirófano ortopédico moderno en tonos azul oscuro y cian. Alterna a la Dra. Nova con clips de archivo libres de copyright de cirugía ortopédica y animaciones anatómicas 3D limpias de hombro (silla de playa, escápula, húmero proximal) y codo sobre mesa auxiliar radiolúcida, con textos breves en español.
REGLA CRÍTICA DE LOCUCIÓN: Lee únicamente el texto que aparece dentro de "Locución exacta" en cada escena. No leas en voz alta títulos, indicaciones visuales ni textos en pantalla. Respeta pausas breves donde aparezcan puntos suspensivos (...).

---

ESCENA 1 — El reto del miembro superior y la cercanía al tórax
Visual: Plano medio de Dra. Nova, pasando a una vista esquemática limpia del brazo y hombro junto al torso, mostrando cómo al acercarse al pecho sube la potencia del equipo y la dispersión hacia cara y cuello.
Texto en pantalla: "MÓDULO 5 · VIDEO 1: HOMBRO, HÚMERO Y CODO | Alta movilidad y proximidad al tórax"
Locución exacta:
"Bienvenidos al quinto y último módulo del programa. Subimos ahora al miembro superior y a la columna vertebral. A diferencia del fémur, aquí los huesos son más delgados y la articulación se mueve con mucha facilidad... pero existe un reto importante. Cuando operamos el hombro o el húmero cerca del pecho, el grosor del tórax obliga al Arco en C a elevar su potencia y genera fuerte radiación dispersa hacia la cara y la tiroides del equipo. Por eso el orden en la mesa es fundamental."

ESCENA 2 — Húmero proximal en Silla de Playa (AO Estación 1)
Visual: Gráfico animado de un paciente semi-sentado en silla de playa con el Arco en C ingresando desde la cabecera, y dos pantallas limpias mostrando la proyección AP de Grashey (espacio articular abierto) y la vista en "Y" escapular.
Texto en pantalla: "AO ESTACIÓN 1 (Húmero): Posición Beach Chair · True AP (Grashey) · Vista en 'Y' de escápula"
Locución exacta:
"En fracturas de húmero proximal, la Estación uno de AO Trauma sitúa al paciente semi-incorporado en posición de silla de playa... conocida en inglés como Beach Chair. Así el Arco en C entra cómodamente desde la cabecera de la camilla. Recuerda que la articulación del hombro está girada de forma natural entre treinta y cuarenta y cinco grados hacia atrás. Si disparas de frente a la mesa, los huesos se montan unos sobre otros. Por eso debes rotar el haz para lograr una True AP —término en inglés para proyección anteroposterior verdadera, llamada vista de Grashey—, donde se ve limpia la línea entre la cabeza del húmero y la escápula, complementada con la proyección en Y o axilar."

ESCENA 3 — Control dinámico de los tornillos calcar
Visual: Animación cercana de la cabeza del húmero con placa bloqueada y tornillos inferiores sosteniendo el hueso, rotando suavemente mientras un indicador verde confirma que la punta no perfora la articulación.
Texto en pantalla: "TORNILLOS CALCAR: Rotación dinámica suave para descartar perforación articular"
Locución exacta:
"Al fijar una placa bloqueada o un clavo en el hombro, el momento crítico es comprobar los tornillos inferiores internos, llamados tornillos del calcar, que sostienen la cabeza del húmero para que no colapse. Mediante pulsos cortos mientras el cirujano rota suavemente el brazo hacia adentro y hacia afuera, todo el equipo confirma que ningún tornillo haya perforado la superficie de la articulación."

ESCENA 4 — Codo y húmero distal: gira el brazo, no el Arco en C
Visual: Comparativa en dos mitades: izquierda (X roja) intentando rotar 90 grados el pesado arco con la mesa auxiliar puesta y chocando con ella; derecha (check verde) flexionando el codo a 90 grados con el pulgar hacia arriba bajo haz vertical.
Texto en pantalla: "CODO LATERAL: Flexionar codo a 90° (pulgar arriba) con haz vertical -> Sin colisiones"
Locución exacta:
"Y al bajar hacia el codo o la parte distal del húmero, recuerda una regla de oro que ahorra minutos y evita accidentes en mesa auxiliar radiolúcida. Para obtener la proyección lateral pura del codo, jamás intentes girar noventa grados todo el brazo mecánico del Arco en C alrededor de la camilla, porque arriesgas chocar contra los soportes y contaminar el campo estéril. La técnica correcta es mucho más simple: deja el arco quieto disparando en vertical, flexiona suavemente el codo del paciente a noventa grados apoyando el borde interno del antebrazo con el pulgar apuntando al techo, y dispara en un segundo. Solo si una lesión asociada impide flexionar el codo, primero se retira la mesa auxiliar y después se rota el arco."

ESCENA 5 — Cierre y llamado al Minijuego 1
Visual: Dra. Nova mirando a cámara con entusiasmo, invitando al primer minijuego del módulo.
Texto en pantalla: "SIGUIENTE PASO: MINIJUEGO 1 — HOMBRO Y CODO ORTOGONAL"
Locución exacta:
"Posicionar bien al paciente casi siempre es más rápido y seguro que forzar la máquina. Entra ahora al minijuego Hombro y Codo Ortogonal para alinear la vista de Grashey, revisar los tornillos del calcar y lograr la lateral de codo sin colisiones. ¡Nos vemos en el segundo video!"
```

### Solo Locución Limpia (`m5_v1`)
> Bienvenidos al quinto y último módulo del programa. Subimos ahora al miembro superior y a la columna vertebral. A diferencia del fémur, aquí los huesos son más delgados y la articulación se mueve con mucha facilidad... pero existe un reto importante. Cuando operamos el hombro o el húmero cerca del pecho, el grosor del tórax obliga al Arco en C a elevar su potencia y genera fuerte radiación dispersa hacia la cara y la tiroides del equipo. Por eso el orden en la mesa es fundamental.
>
> En fracturas de húmero proximal, la Estación uno de AO Trauma sitúa al paciente semi-incorporado en posición de silla de playa... conocida en inglés como Beach Chair. Así el Arco en C entra cómodamente desde la cabecera de la camilla. Recuerda que la articulación del hombro está girada de forma natural entre treinta y cuarenta y cinco grados hacia atrás. Si disparas de frente a la mesa, los huesos se montan unos sobre otros. Por eso debes rotar el haz para lograr una True AP —término en inglés para proyección anteroposterior verdadera, llamada vista de Grashey—, donde se ve limpia la línea entre la cabeza del húmero y la escápula, complementada con la proyección en Y o axilar.
>
> Al fijar una placa bloqueada o un clavo en el hombro, el momento crítico es comprobar los tornillos inferiores internos, llamados tornillos del calcar, que sostienen la cabeza del húmero para que no colapse. Mediante pulsos cortos mientras el cirujano rota suavemente el brazo hacia adentro y hacia afuera, todo el equipo confirma que ningún tornillo haya perforado la superficie de la articulación.
>
> Y al bajar hacia el codo o la parte distal del húmero, recuerda una regla de oro que ahorra minutos y evita accidentes en mesa auxiliar radiolúcida. Para obtener la proyección lateral pura del codo, jamás intentes girar noventa grados todo el brazo mecánico del Arco en C alrededor de la camilla, porque arriesgas chocar contra los soportes y contaminar el campo estéril. La técnica correcta es mucho más simple: deja el arco quieto disparando en vertical, flexiona suavemente el codo del paciente a noventa grados apoyando el borde interno del antebrazo con el pulgar apuntando al techo, y dispara en un segundo.
>
> Posicionar bien al paciente casi siempre es más rápido y seguro que forzar la máquina. Entra ahora al minijuego Hombro y Codo Ortogonal para alinear la vista de Grashey, revisar los tornillos del calcar y lograr la lateral de codo sin colisiones. ¡Nos vemos en el segundo video!

---

# VIDEO 2 (`m5_v2`): Radio Distal, Escafoides y la Trampa del Mini C-Arm
* **Archivo destino:** `M05_V02_Muneca_MiniCArm.mp4`
* **Duración estimada:** ~3:20 minutos (~495 palabras)
* **Objetivo pedagógico:** Enseñar las proyecciones clave de muñeca con placa volar de radio distal (AO Estación 2: PA inclinada ~11° y lateral inclinada ~22° para la articulación, oblicuas a 45° para la DRUJ y vista tangencial dorsal para el tendón EPL) y escafoides, y transmitir dos alertas críticas de bioseguridad en manos: la paradoja del Mini C-Arm (dispersa menos, pero en Vosbikian 2014 mostró más salida por caso y las manos del cirujano recibieron cerca del doble) y el mito peligroso de los guantes plomados dentro del haz.
* **Siglas y términos en inglés explicados:** `PA`, `DRUJ`, `EPL`, `Mini C-Arm`, `ABC`.
* **Versión provisional (2026-12-14):** la plataforma usa uno provisional sin presentadora; su guion está en [`provisionales/guion_m5_v2_provisional.md`](provisionales/guion_m5_v2_provisional.md). Antes de producir este en HeyGen, conviene aplicarle las correcciones de ese guion: escafoides con «unos 15 a 30 grados» en vez de «treinta grados», y sin los «veinte centímetros» ni los «quince centímetros» (sin fuente que aplique a todos los equipos).
* **Corregido el 2026-12-14:** la versión anterior decía que el mini arco «emite mucha menos radiación por caso». En Vosbikian 2014 fue al revés: la salida por caso fue mayor en el mini arco (mediana 10 frente a 0,7 mGy); lo que es menor es la dispersión.
* **Cifras corregidas el 2026-12-10** según `docs/rediseno_minijuegos.md` (sección 2): la versión anterior decía «inclinación 11°–15° + oblicuas 20°–30°» y «Table Effect = 10x».

## Prompt Maestro Listo para Copiar y Pegar en HeyGen Video Agent

```text
INSTRUCCIONES PARA HEYGEN VIDEO AGENT:
Crea un video educativo médico completo en español, en formato horizontal 16:9, de aproximadamente 3 minutos y 20 segundos.
Presentadora única: usa mi Custom Avatar "Dra. Nova" con tono didáctico y de firme advertencia en bioseguridad para manos, dirigido a instrumentadores quirúrgicos, auxiliares de enfermería, tecnólogos y cirujanos.
Estilo visual: estética quirúrgica moderna (azul oscuro, cian, rojo de alerta). Alterna a la Dra. Nova con animaciones anatómicas limpias de muñeca, radio distal, placa volar, escafoides y manos usando pinzas largas frente a un Mini Arco en C, más clips de archivo libres de copyright.
REGLA CRÍTICA DE LOCUCIÓN: Lee únicamente el texto que aparece dentro de "Locución exacta" en cada escena. No leas en voz alta títulos, indicaciones visuales ni textos en pantalla. Respeta pausas breves donde aparezcan puntos suspensivos (...).

---

ESCENA 1 — Radio distal: proteger la DRUJ y el tendón EPL (AO Estación 2)
Visual: Plano medio de Dra. Nova seguido de una animación anatómica de muñeca con placa volar y tornillos: primero la PA inclinada ~11° y la lateral inclinada ~22° mostrando la superficie articular, luego una oblicua a 45° abriendo la articulación radiocubital distal y por último la vista tangencial dorsal detectando un tornillo largo que sobresale bajo un tendón en el dorso (invisible en la lateral).
Texto en pantalla: "AO ESTACIÓN 2 (Radio Distal): PA 11° y lateral 22° (articulación) · Oblicua 45° (DRUJ) · Tangencial dorsal (tendón EPL)"
Locución exacta:
"En este segundo video bajamos a la muñeca y la mano, donde un milímetro marca la diferencia entre una mano funcional o una lesión crónica. En fracturas de radio distal fijadas con placa volar —Estación dos de AO Trauma—, cada pregunta tiene su proyección. La PA inclinada unos once grados y la lateral inclinada unos veintidós grados siguen la caída natural de la muñeca y muestran si un tornillo entra en la articulación. Para la DRUJ... siglas en inglés de Distal Radioulnar Joint, o articulación radiocubital distal, usamos oblicuas a cuarenta y cinco grados: un tornillo dentro de ella bloquearía el giro de la muñeca. Y para el dorso usamos la vista tangencial dorsal, la única que muestra si un tornillo demasiado largo sobresale cerca del tubérculo de Lister, rozando hasta romper el tendón EPL —Extensor Pollicis Longus, el tendón extensor largo del pulgar—. Ojo: en la lateral, ese tornillo puede quedar escondido."

ESCENA 2 — Proyección especial de escafoides
Visual: Gráfico animado limpio de una mano girada hacia el lado del meñique (desviación cubital) y ligeramente inclinada hacia atrás a 30 grados, mostrando el hueso escafoides completamente estirado sin superposición.
Texto en pantalla: "ESCAFOIDES: Desviación cubital extrema + Extensión dorsal de 30°"
Locución exacta:
"Y cuando operamos el hueso escafoides de la muñeca, los huesecillos del carpo tienden a montarse entre sí en una toma normal. Para ver el escafoides largo y despejado, coloca la muñeca en desviación cubital máxima —inclinada hacia el dedo meñique— con una ligera extensión dorsal de treinta grados, y cierra el colimador sobre ese punto exacto."

ESCENA 3 — Alerta máxima: la paradoja del Mini C-Arm (Vosbikian et al., 2014)
Visual: Animación en dos columnas: a la izquierda, la salida por caso que mostró cada equipo (mini arco 10 mGy frente a 0,7 mGy del arco grande, medianas); a la derecha, las manos del cirujano reciben cerca del doble (alerta roja) porque trabajan más tiempo y más cerca. Luego, la mano del cirujano dentro del haz o junto al tubo (X roja) frente al cirujano del lado del detector, con el equipo vertical y pinzas largas (check verde). La mano del paciente apoyada sobre el detector se muestra como correcta.
Texto en pantalla: "PARADOJA MINI C-ARM: dispersa menos... pero tus manos reciben ~2x | Lado del detector · vertical · manos fuera del haz"
Locución exacta:
"Ahora escucha una de las alertas de bioseguridad más urgentes de todo el curso. En cirugía de mano es muy común usar un equipo portátil llamado Mini C-Arm... es decir, Mini Arco en C. Por ser pequeño, muchos creen que casi no irradia. ¡Error grave! Es cierto que dispersa menos radiación hacia la sala, pero el estudio de Vosbikian encontró que las manos del cirujano recibieron cerca del doble de dosis que con el arco grande... porque el tubo trabaja muy cerca de la piel y las manos quedan junto al haz. El peligro no es que la mano del paciente descanse sobre el detector: eso está bien. El peligro son tus manos dentro del haz o cerca del tubo. Trabaja del lado del detector, con el equipo en posición vertical, viste equipo plomado completo y respeta veinte centímetros mínimos de distancia foco-piel."

ESCENA 4 — El mito peligroso de los guantes plomados y uso de pinzas largas
Visual: Gráfico animado de un guante plomado metido en el haz haciendo que el sensor ABC dispare la potencia al máximo (alerta ámbar), reemplazado por una pinza de Kocher larga sosteniendo el fragmento óseo con los dedos a >15 cm del cono de rayos.
Texto en pantalla: "MITO DEL GUANTE PLOMADO: Dispara el ABC y crea rebote interno | Usar pinzas largas (>15 cm)"
Locución exacta:
"Y atención a otro mito peligroso: pensar que unos guantes quirúrgicos plomados te autorizan a meter los dedos dentro del rayo directo. Si colocas un guante con plomo en el centro de la imagen, el sensor ABC —Automatic Brightness Control, Control Automático de Brillo— detecta esa densidad y dispara la potencia al máximo, aumentando la radiación y generando rebotes internos contra tu propia piel. La regla es absoluta: manos fuera del haz primario siempre... usa pinzas de Kocher largas o sujetadores radiolúcidos para mantener los dedos a más de quince centímetros del rayo."

ESCENA 5 — Cierre y llamado al Minijuego 2
Visual: Dra. Nova mirando a cámara con firmeza protectora invitando al segundo minijuego del módulo.
Texto en pantalla: "SIGUIENTE PASO: MINIJUEGO 2 — MUÑECA Y MANOS FUERA DEL HAZ"
Locución exacta:
"Proteger el tendón del pulgar del paciente y proteger tus propias manos va de la mano. Entra al minijuego Muñeca y Manos Fuera del Haz para detectar tornillos peligrosos en el radio distal, posicionar el escafoides y operar con seguridad alrededor del Mini Arco. ¡Nos vemos en el último video del curso!"
```

### Solo Locución Limpia (`m5_v2`)
> En este segundo video bajamos a la muñeca y la mano, donde un milímetro marca la diferencia entre una mano funcional o una lesión crónica. En fracturas de radio distal fijadas con placa volar —Estación dos de AO Trauma—, cada pregunta tiene su proyección. La PA inclinada unos once grados y la lateral inclinada unos veintidós grados siguen la caída natural de la muñeca y muestran si un tornillo entra en la articulación. Para la DRUJ... siglas en inglés de Distal Radioulnar Joint, o articulación radiocubital distal, usamos oblicuas a cuarenta y cinco grados: un tornillo dentro de ella bloquearía el giro de la muñeca. Y para el dorso usamos la vista tangencial dorsal, la única que muestra si un tornillo demasiado largo sobresale cerca del tubérculo de Lister, rozando hasta romper el tendón EPL —Extensor Pollicis Longus, el tendón extensor largo del pulgar—. Ojo: en la lateral, ese tornillo puede quedar escondido.
>
> Y cuando operamos el hueso escafoides de la muñeca, los huesecillos del carpo tienden a montarse entre sí en una toma normal. Para ver el escafoides largo y despejado, coloca la muñeca en desviación cubital máxima —inclinada hacia el dedo meñique— con una ligera extensión dorsal de treinta grados, y cierra el colimador sobre ese punto exacto.
>
> Ahora escucha una de las alertas de bioseguridad más urgentes de todo el curso. En cirugía de mano es muy común usar un equipo portátil llamado Mini C-Arm... es decir, Mini Arco en C. Por ser pequeño, muchos creen que casi no irradia. ¡Error grave! Es cierto que dispersa menos radiación hacia la sala, pero el estudio de Vosbikian encontró que las manos del cirujano recibieron cerca del doble de dosis que con el arco grande... porque el tubo trabaja muy cerca de la piel y las manos quedan junto al haz. El peligro no es que la mano del paciente descanse sobre el detector: eso está bien. El peligro son tus manos dentro del haz o cerca del tubo. Trabaja del lado del detector, con el equipo en posición vertical, viste equipo plomado completo y respeta veinte centímetros mínimos de distancia foco-piel.
>
> Y atención a otro mito peligroso: pensar que unos guantes quirúrgicos plomados te autorizan a meter los dedos dentro del rayo directo. Si colocas un guante con plomo en el centro de la imagen, el sensor ABC —Automatic Brightness Control, Control Automático de Brillo— detecta esa densidad y dispara la potencia al máximo, aumentando la radiación y generando rebotes internos contra tu propia piel. La regla es absoluta: manos fuera del haz primario siempre... usa pinzas de Kocher largas o sujetadores radiolúcidos para mantener los dedos a más de quince centímetros del rayo.
>
> Proteger el tendón del pulgar del paciente y proteger tus propias manos va de la mano. Entra al minijuego Muñeca y Manos Fuera del Haz para detectar tornillos peligrosos en el radio distal, posicionar el escafoides y operar con seguridad alrededor del Mini Arco. ¡Nos vemos en el último video del curso!

---

# VIDEO 3 (`m5_v3`): Columna Vertebral, Paralelaje, Dosimetría Espinal y Cierre
* **Archivo destino:** `M05_V03_Columna_Cierre.mp4`
* **Duración estimada:** ~3:25 minutos (~505 palabras)
* **Objetivo pedagógico:** Enseñar los principios fluoroscópicos críticos en cirugía de columna (paralelaje vertebral, criterios de AP verdadera y reto lateral C7–T1), los hallazgos dosimétricos de Lee et al. (2012, *Spine*: mama, dosis directa en manos ≥ 20 veces la dispersa y giro de cabeza al disparar; sin cifra de ángulo ni de porcentaje, que no se pudieron verificar), el control tomográfico 3D / O-Arm en tornillos pediculares, y realizar el cierre integral del curso conectando con el último minijuego y el Examen Final de Certificación (90%).
* **Siglas y términos en inglés explicados:** `AP`, `O-Arm`, `CBCT`.
* **Versión provisional (2026-12-14):** la plataforma usa uno provisional sin presentadora; su guion está en [`provisionales/guion_m5_v3_provisional.md`](provisionales/guion_m5_v3_provisional.md), con los hallazgos de Lee 2012 tal como los trae el resumen (incluida la distancia).

## Prompt Maestro Listo para Copiar y Pegar en HeyGen Video Agent

```text
INSTRUCCIONES PARA HEYGEN VIDEO AGENT:
Crea un video educativo médico completo en español, en formato horizontal 16:9, de aproximadamente 3 minutos y 25 segundos.
Presentadora única: usa mi Custom Avatar "Dra. Nova" comenzando con máxima precisión técnica para cirugía de columna y cerrando con un tono cálido, inspirador y de orgullo profesional dirigido a todo el equipo de quirófano (instrumentadores, auxiliares de enfermería, tecnólogos y médicos).
Estilo visual: quirófano moderno en azul marino oscuro, cian médico y acentos dorados hacia el cierre final. Alterna a la Dra. Nova con animaciones anatómicas limpias de columna vertebral (paralelaje central, pedículos simétricos, giro de cabeza al disparar, corte axial 3D pedicular) y clips de archivo libres de copyright.
REGLA CRÍTICA DE LOCUCIÓN: Lee únicamente el texto que aparece dentro de "Locución exacta" en cada escena. No leas en voz alta títulos, indicaciones visuales ni textos en pantalla. Respeta pausas breves donde aparezcan puntos suspensivos (...).

---

ESCENA 1 — Columna vertebral: paralelaje y vista AP verdadera
Visual: Plano medio de Dra. Nova seguido de una animación 3D de vértebras lumbares bajo un cono divergente de rayos X: cuando la vértebra está en el borde se ven bordes dobles; cuando se centra exactamente en el medio de la pantalla los platillos forman una sola línea nítida y la apófisis espinosa queda equidistante entre ambos pedículos.
Texto en pantalla: "COLUMNA VERTEBRAL: Centrar la vértebra evita el paralelaje | Platillos nítidos y pedículos simétricos"
Locución exacta:
"Llegamos al video final de nuestro entrenamiento con el territorio más delicado de todos: la cirugía de columna vertebral. Aquí un milímetro de desviación en un tornillo transpedicular puede comprometer la médula o los nervios, y el Arco en C es literalmente la brújula del equipo. Debes recordar una regla física clave: el efecto paralelaje. Como los rayos salen del tubo abriéndose en forma de cono, solo los rayos del centro viajan perfectamente rectos. Por eso, la vértebra exacta que estás operando debe quedar siempre en el centro de la pantalla. En una AP —anteroposterior— verdadera, sus bordes superior e inferior se ven como una sola línea nítida sin doble sombra, y la apófisis espinosa queda centrada entre ambos pedículos... y en la vista lateral de cuello bajo, entre la séptima vértebra cervical y la primera torácica, suele requerirse tracción suave de los hombros para despejar el hueso."

ESCENA 2 — Dosimetría espinal y giro de cabeza (Lee et al., 2012 en Spine)
Visual: Gráfico animado mostrando tasas en columna: manos en el haz en alerta roja (dosis directa ≥ 20 veces la dispersa), pecho protegido, y una demostración limpia de la regla de girar la cabeza en dirección contraria al paciente durante el disparo.
Texto en pantalla: "ESTUDIO LEE (Spine 2012): Manos en el haz ≥ 20x la dispersa · Mama mayor scatter · Girar la cabeza al disparar"
Locución exacta:
"En columna se usan energías altas y disparos frecuentes. El estudio de Lee y colaboradores en la revista Spine demostró dos datos críticos: el tejido mamario es el que más radiación dispersa absorbe en el tronco, y la dosis directa en las manos que entran al haz es al menos veinte veces la radiación dispersa. Pero también descubrieron una maniobra sencilla que no cuesta nada: con o sin gafas plomadas, girar la cabeza hacia el lado opuesto al paciente en el segundo exacto del disparo reduce la radiación que llega a tus ojos y tiroides."

ESCENA 3 — Control 3D con Arco CBCT y sistema O-Arm
Visual: Animación limpia de un equipo rotando 3D alrededor de la columna y proyectando un corte axial donde un tornillo pedicular roza el canal medular, permitiendo corregirlo antes de terminar la cirugía.
Texto en pantalla: "VERIFICACIÓN 3D (CBCT / O-Arm): Confirma tornillos transpediculares antes de cerrar piel"
Locución exacta:
"Por esa exigencia milimétrica, hoy las cirugías complejas de columna se apoyan en arcos tres D de tipo CBCT —Cone-Beam Computed Tomography, tomografía de haz cónico— o en sistemas O-Arm... que en inglés significa brazo en forma de O, un anillo cerrado que gira alrededor de la mesa. Sus cortes tomográficos confirman en vivo que ningún tornillo haya invadido el canal medular antes de cerrar la herida."

ESCENA 4 — Síntesis de los pilares S.E.R. y despedida del curso
Visual: Dra. Nova en primer plano cálido y luminoso con íconos elegantes de los 5 módulos y las letras S.E.R. (Seguridad, Eficiencia, Responsabilidad) iluminándose suavemente a su lado.
Texto en pantalla: "FILOSOFÍA S.E.R.: Seguridad · Eficiencia · Responsabilidad | Guardián invisible del quirófano"
Locución exacta:
"Colegas de todo el equipo quirúrgico: han recorrido un camino completo desde los fundamentos de la física y los pilares S.E.R. —Seguridad, Eficiencia y Responsabilidad—, pasando por el blindaje ALARA, la consola, la cinemática del arco y las proyecciones reales de miembro inferior, superior y columna. Dominar el Arco en C te convierte en el guardián invisible de la salud de tus compañeros y del paciente que confía en nosotros."

ESCENA 5 — Reto final: Minijuego 3 y Examen de Certificación
Visual: Dra. Nova sonriendo con orgullo, señalando la tarjeta de cierre hacia el último minijuego y el Examen Final con sello dorado de 90%.
Texto en pantalla: "SIGUIENTE: MINIJUEGO 3 (DESAFÍO ESPINAL 3D) -> EXAMEN FINAL (Mínimo 90%)"
Locución exacta:
"Para cerrar la fase práctica, entra ahora al último minijuego: Desafío Espinal tres D, donde corregirás el paralelaje vertebral, aplicarás el giro de cabeza y revisarás tornillos en tres dimensiones. Al completarlo, se abrirá tu Examen Final de Certificación, que exige un noventa por ciento para obtener tu diploma verificable. ¡Mucho éxito en tu examen y nos vemos en quirófano!"
```

### Solo Locución Limpia (`m5_v3`)
> Llegamos al video final de nuestro entrenamiento con el territorio más delicado de todos: la cirugía de columna vertebral. Aquí un milímetro de desviación en un tornillo transpedicular puede comprometer la médula o los nervios, y el Arco en C es literalmente la brújula del equipo. Debes recordar una regla física clave: el efecto paralelaje. Como los rayos salen del tubo abriéndose en forma de cono, solo los rayos del centro viajan perfectamente rectos. Por eso, la vértebra exacta que estás operando debe quedar siempre en el centro de la pantalla. En una AP —anteroposterior— verdadera, sus bordes superior e inferior se ven como una sola línea nítida sin doble sombra, y la apófisis espinosa queda centrada entre ambos pedículos... y en la vista lateral de cuello bajo, entre la séptima vértebra cervical y la primera torácica, suele requerirse tracción suave de los hombros para despejar el hueso.
>
> En columna se usan energías altas y disparos frecuentes. El estudio de Lee y colaboradores en la revista Spine demostró dos datos críticos: el tejido mamario es el que más radiación dispersa absorbe en el tronco, y la dosis directa en las manos que entran al haz es al menos veinte veces la radiación dispersa. Pero también descubrieron una maniobra sencilla que no cuesta nada: con o sin gafas plomadas, girar la cabeza hacia el lado opuesto al paciente en el segundo exacto del disparo reduce la radiación que llega a tus ojos y tiroides.
>
> Por esa exigencia milimétrica, hoy las cirugías complejas de columna se apoyan en arcos tres D de tipo CBCT —Cone-Beam Computed Tomography, tomografía de haz cónico— o en sistemas O-Arm... que en inglés significa brazo en forma de O, un anillo cerrado que gira alrededor de la mesa. Sus cortes tomográficos confirman en vivo que ningún tornillo haya invadido el canal medular antes de cerrar la herida.
>
> Colegas de todo el equipo quirúrgico: han recorrido un camino completo desde los fundamentos de la física y los pilares S.E.R. —Seguridad, Eficiencia y Responsabilidad—, pasando por el blindaje ALARA, la consola, la cinemática del arco y las proyecciones reales de miembro inferior, superior y columna. Dominar el Arco en C te convierte en el guardián invisible de la salud de tus compañeros y del paciente que confía en nosotros.
>
> Para cerrar la fase práctica, entra ahora al último minijuego: Desafío Espinal tres D, donde corregirás el paralelaje vertebral, aplicarás el giro de cabeza y revisarás tornillos en tres dimensiones. Al completarlo, se abrirá tu Examen Final de Certificación, que exige un noventa por ciento para obtener tu diploma verificable. ¡Mucho éxito en tu examen y nos vemos en quirófano!

---

## Minijuegos del Módulo 5 (simulador 2D, escena `Simulador`)

La especificación detallada de cada juego (lección, verbo, pantalla, casos, éxito, errores y lo que quedó fuera) está en [`docs/rediseno_minijuegos.md`](../rediseno_minijuegos.md), sección 4. Esta sección es un resumen para el equipo de producción de videos: cada video debe preparar lo que su juego pide hacer. Los juegos se arman en la escena única `Simulador` de Unity (ya no hay escenas `ModuloNN`) y los casos vienen del banco del servidor (`server/config/simulatorCases/`).

> Actualizado el 2026-12-10: la versión anterior describía los juegos del simulador 3D (borrados en la etapa F5), con otros códigos de error y cifras que la sección 2 de `rediseno_minijuegos.md` corrigió.

| Paso | Juego | Qué hace el estudiante | Códigos de error |
|---|---|---|---|
| `m5_s1` | **Hombro y Codo** | Angula el arco y dispara hasta abrir la interlínea glenohumeral (Grashey, 30–45° según la glena; por confirmar con el equipo clínico), rota el húmero bajo fluoroscopia y toca el tornillo del calcar si asoma, y elige cómo tomar la lateral del codo sin chocar con la mesa. | `SE_FALSE_AP_SHOULDER`, `SE_CALCAR_BREACH_MISSED`, `SE_ELBOW_GANTRY_COLLISION`, `SE_FALSE_ALARM` (tocar donde no asoma ningún tornillo) |
| `m5_s2` | **Muñeca y Manos Fuera del Haz** | Responde las preguntas del cirujano sobre la placa volar con la proyección que las muestra (PA ~11° y lateral ~22° para la articulación, oblicua a 45° para la DRUJ, tangencial dorsal para el tendón EPL) tocando el tornillo en la imagen; alarga el escafoides con desviación cubital y extensión; arma el mini arco (vertical, cirujano del lado del detector, pinza de más de 15 cm, sin guante plomado en el haz). | `WM_DORSAL_SCREW_MISSED`, `WM_DRUJ_SCREW_MISSED`, `WM_WRONG_VIEW`, `WM_HAND_IN_BEAM`, `WM_LEAD_GLOVE_IN_BEAM` |
| `m5_s3` | **Desafío Espinal** | Centra la vértebra hasta que los platillos se vean como una sola línea, toma la lateral con el gesto doble (mantener el giro de cabeza a la vez que el pedal), gafas, manos fuera y tracción de hombros en C7–T1, y toca en el CBCT axial el tornillo que entra al canal. | `SP_PARALLAX_ERROR`, `SP_NO_HEAD_TURN`, `SP_HANDS_IN_BEAM`, `SP_PEDICLE_BREACH_MISSED` |
