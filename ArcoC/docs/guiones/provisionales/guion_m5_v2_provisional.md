# GUION PROVISIONAL — MÓDULO 5, VIDEO 2 (`m5_v2`): Radio Distal, Escafoides y Mini Arco en C

> **Qué es este archivo.** Es el guion del video **provisional** del `m5_v2`, hecho sin HeyGen (2026-12-14) para mostrar el curso completo a inversores mientras se consigue el financiamiento. **No reemplaza** al guion de producción: el prompt para HeyGen con la Dra. Nova sigue en [`../guion_modulo_5.md`](../guion_modulo_5.md), sección «VIDEO 2», y cuando se produzca ese video este provisional se retira.
>
> **Cómo se hizo el video:** igual que el [`m4_v3` provisional](guion_m4_v3_provisional.md): animaciones generadas por código (canvas grabado cuadro a cuadro con el Chromium de Playwright), voz sintética en español con [Piper](https://github.com/rhasspy/piper), montaje con FFmpeg a 1920×1080 y 30 cuadros por segundo, y `scripts/prepare-module-videos.ps1` para la versión web. **Sin presentadora.** Lleva el rótulo «Versión preliminar».
>
> **Diferencias con el guion de HeyGen (por rigor):**
> 1. **Se corrigió la paradoja del mini arco.** El guion de HeyGen decía que el mini arco «emite mucha menos radiación por caso». En Vosbikian et al. 2014 fue al revés: la salida que mostró el equipo por caso fue **mayor** en el mini arco (mediana **10 mGy** frente a **0,7 mGy** del arco grande) y el dosímetro de anillo del cirujano registró cerca del **doble** (1000 mrem en 89 casos frente a 380 en 71). Lo que es menor es la **dispersión**. Se avisa que fueron dos cirujanos con un equipo cada uno. La misma corrección se hizo en el guion de HeyGen, en la lectura 5 y en `rediseno_minijuegos.md`.
> 2. **Escafoides:** el guion de HeyGen decía «extensión dorsal de treinta grados». Las referencias de técnica dan entre 10–15° (vista PA con desviación cubital) y 15–30° (vistas axiales), según la variante. Se dice «unos 15 a 30 grados, extendiendo la muñeca o angulando el haz hacia el codo», **por confirmar con el equipo clínico**.
> 3. **Se quitaron** «veinte centímetros mínimos de distancia foco-piel» (es una norma de EE. UU. para usos específicos y no aplica igual a todos los equipos) y «dedos a más de quince centímetros del rayo»: quedan «manos fuera del haz» y «pinzas largas».
> 4. **Se agregó** el estudio de configuraciones del mini arco: en horizontal la mano recibió muchísimo más que en vertical.
> 5. **No se atribuye a AO Trauma** la técnica de las proyecciones. «Estación 2» queda como el nombre del curso.
>
> **Fuente exacta de la narración:** [`scripts/provisional-videos/m5_v2.narration.json`](../../../scripts/provisional-videos/m5_v2.narration.json) (frase por frase, con lo que se lee y el subtítulo). Si cambia el texto, se cambia allí y aquí.
>
> **Duración:** ~4:27 minutos (la voz sintética es más pausada que la de HeyGen).

---

## Escenas

### Escena 0 — Portada (≈ 5 s, sin voz)
**Pantalla:** «Módulo 5 · Video 2» / «Muñeca y mano» / «Radio distal, escafoides y mini arco en C», con el monitor del radio distal pasando de dos bordes a una línea.

### Escena 1 — Radio distal: ¿entró un tornillo en la articulación?
**Pantalla:** A la izquierda, corte sagital del radio distal (volar a la izquierda) con la placa volar, un tornillo cuya punta cruza la superficie articular y los rayos que pasan de horizontales a inclinados 11°. A la derecha, el monitor en PA: con el haz recto, los bordes dorsal y volar se ven como dos líneas y la punta se esconde entre ellas; inclinado, queda una sola línea y la punta se marca en ámbar. Rótulo: «PA inclinada ~11° · Lateral inclinada ~22°».
**Locución:**
> En este segundo video bajamos a la muñeca, donde un milímetro separa una mano funcional de una lesión crónica. En las fracturas del radio distal fijadas con placa volar, cada pregunta del cirujano tiene su proyección. Primera pregunta: ¿entró un tornillo en la articulación? La superficie articular del radio está inclinada. En una toma recta, el haz la cruza en diagonal y la punta de un tornillo puede esconderse. Por eso se usa una PA inclinada unos 11 grados y una lateral inclinada unos 22 grados, que siguen la inclinación natural del radio. Así el haz corre paralelo a la superficie articular, y cualquier punta que la cruce se ve.

### Escena 2 — DRUJ y tendón EPL: oblicuas y tangencial dorsal
**Pantalla:** Corte transversal de la muñeca (dorsal arriba): radio con el tubérculo de Lister, el tendón EPL en ámbar, el cúbito y la placa volar con sus tornillos. Primero, una oblicua a 45° muestra un tornillo dentro de la articulación radiocubital distal (rojo). Después, un tornillo dorsal sobresale bajo el EPL; dos paneles comparan la tangencial dorsal (✓, la punta sobresale) con la lateral (✗, la punta queda dentro de la sombra del hueso, que llega hasta el tubérculo de Lister).
**Locución:**
> Segunda pregunta: ¿entró un tornillo en la articulación radiocubital distal? En inglés, Distal Radioulnar Joint, o DRUJ. Se revisa con oblicuas a 45 grados. Un tornillo dentro de esa articulación bloquearía el giro del antebrazo. Tercera pregunta: ¿sobresale un tornillo por el dorso? Para eso está la vista tangencial dorsal, que mira el dorso del radio de punta. Un tornillo demasiado largo cerca del tubérculo de Lister puede rozar y romper el tendón extensor largo del pulgar, EPL por su nombre en inglés, Extensor Pollicis Longus. Ojo: en la lateral, ese tornillo puede quedar escondido. En la tangencial dorsal se ve.

### Escena 3 — Escafoides: alargarlo para verlo
**Pantalla:** Mano en PA: la muñeca se lleva a desviación cubital y luego se inclina; el escafoides (ámbar) se alarga; el colimador se cierra sobre él. A la derecha, los tres pasos numerados.
**Locución:**
> En el escafoides, el problema es otro: el hueso está inclinado, y en una toma normal se ve acortado y montado sobre sus vecinos. Para verlo largo y despejado, la muñeca se lleva a desviación cubital, es decir, hacia el meñique. Y se suma una inclinación de unos 15 a 30 grados, extendiendo la muñeca o angulando el haz hacia el codo. Después se cierra el colimador sobre el escafoides.

### Escena 4 — La paradoja del mini arco en C (Vosbikian et al., 2014)
**Pantalla:** Primero, el arco en C grande y el mini arco con la creencia «Es pequeño, casi no irradia». Luego las barras de Vosbikian 2014: salida por caso (0,7 frente a 10 mGy) y dosis por caso en el anillo del cirujano (≈5 frente a ≈11 mrem), con la fuente. Por último, el mini arco con la mano del paciente sobre el detector, la mano del equipo junto al tubo (✗) y del lado del detector con pinza larga (✓), y un recuadro sobre la posición horizontal.
**Locución:**
> Ahora, una de las alertas de seguridad más importantes del curso. En cirugía de mano se usa mucho un equipo pequeño, el mini arco en C. Por su tamaño, muchos creen que casi no irradia. Vosbikian y colaboradores compararon en 2014 ciento sesenta cirugías reales de dos cirujanos de mano, uno con cada equipo. La salida que mostró el mini arco por caso fue mayor: una mediana de 10 miligray, frente a 0,7 del arco grande. Y el dosímetro de anillo en las manos del cirujano registró cerca del doble de dosis por caso. El mini arco dispersa menos radiación hacia la sala, pero eso no lo hace más seguro para las manos: el tubo trabaja muy cerca y las manos quedan junto al haz. La posición del equipo también cuenta: en otro estudio, con el mini arco en horizontal, la mano recibió muchísimo más que con el equipo vertical. La mano del paciente sí puede apoyarse sobre el detector. Las del equipo, en cambio, trabajan del lado del detector, lejos del tubo, y fuera del haz.

### Escena 5 — El mito del guante plomado
**Pantalla:** Monitor con los huesos de la mano; entra un guante plomado (zona blanca densa) y el medidor del control automático de brillo sube a rojo («más dosis para el paciente y para la mano sin cubrir»). Luego el guante sale y entra una pinza larga; el medidor baja.
**Locución:**
> Otro mito peligroso: creer que un guante plomado permite meter los dedos en el haz directo. Si el guante entra en la imagen, el control automático de brillo detecta esa zona densa y sube la técnica para atravesarla. El resultado es más radiación para el paciente y para la parte de la mano que el guante no cubre. La regla es simple: las manos, fuera del haz primario. Para sujetar, se usan pinzas largas o sujetadores radiolúcidos.

### Escena 6 — Lo que harás en el minijuego
**Pantalla:** Los tres pasos del minijuego «Muñeca y Manos Fuera del Haz»: radio distal, escafoides, mini arco. Al final, «Versión preliminar con narración sintética».
**Locución:**
> Proteger el tendón del paciente y proteger tus propias manos van juntos. En el minijuego Muñeca y Manos Fuera del Haz vas a elegir la proyección para cada pregunta del cirujano y tocar el tornillo que falla, a alargar el escafoides, y a armar el mini arco con las manos fuera del haz. Nos vemos en el último video del curso.

---

## Fuentes

| Dato | Fuente |
|---|---|
| PA inclinada ~11° y lateral inclinada ~22° para tornillos articulares; oblicuas a 45° para la DRUJ; vista tangencial dorsal para tornillos dorsales | [Revisión de la vista tangencial dorsal (PMC11556970)](https://pmc.ncbi.nlm.nih.gov/articles/PMC11556970); [tilt views (PMC4742260)](https://pmc.ncbi.nlm.nih.gov/articles/PMC4742260) |
| Escafoides: desviación cubital e inclinación de 10–30° según la variante | [Radiopaedia, vista PA axial de escafoides](https://radiopaedia.org/articles/scaphoid-pa-axial-view); por confirmar con el equipo clínico |
| Mini arco: salida por caso 10 frente a 0,7 mGy; anillo 1000 mrem/89 casos frente a 380/71; menos dispersión pero no más seguro para las manos | Vosbikian et al., *J Hand Surg Am* 2014;39:1805–1809 ([Drexel](https://researchdiscovery.drexel.edu/esploro/outputs/journalArticle/Radiation-exposure-to-hand-surgeons-hands/991021838155204721)) |
| Mini arco horizontal: la mano recibe muchísimo más que en vertical | [Estudio de configuraciones del mini arco (PMC6917351)](https://pmc.ncbi.nlm.nih.gov/articles/PMC6917351) |
| Guante plomado en el haz: el control automático de brillo sube la técnica | Wagner y Mulhern, *Radiology* 1996 |
