# GUION PROVISIONAL — MÓDULO 4, VIDEO 3 (`m4_v3`): Tobillo, Proyección de Mortaja y Control 3D

> **Qué es este archivo.** Es el guion del video **provisional** del `m4_v3`, hecho sin HeyGen (2026-12-13) para mostrar el curso completo a inversores mientras se consigue el financiamiento. **No reemplaza** al guion de producción: el prompt para HeyGen con la Dra. Nova sigue en [`../guion_modulo_4.md`](../guion_modulo_4.md), sección «VIDEO 3», y cuando se produzca ese video este provisional se retira.
>
> **Cómo se hizo el video:**
> * **Imagen:** animaciones generadas por código (HTML y canvas grabados cuadro a cuadro con el Chromium de Playwright): esquemas del tobillo en corte axial y en el monitor, el arco en C en líneas, la cruz del láser y los cortes del barrido 3D. Paleta del curso: azul marino, cian y ámbar.
> * **Voz:** narración sintética en español con [Piper](https://github.com/rhasspy/piper) (local, de código abierto). **Sin presentadora.**
> * **Montaje:** FFmpeg, 1920×1080 a 30 cuadros por segundo, y luego `scripts/prepare-module-videos.ps1` para la versión web.
> * Lleva en una esquina el rótulo «Versión preliminar».
>
> **Diferencias con el guion de HeyGen (por rigor):**
> 1. **Se quitó** «−38 % de desviación del centro»: Shuler 2013 informa que el láser mejoró la probabilidad de una imagen centrada en rodilla y tobillo, pero no encontré esa cifra.
> 2. **Se quitaron** «hasta uno de cada cinco tornillos mal ubicados pasan invisibles en 2D» y «las reoperaciones bajan de 15–20 % a menos de 2 %»: no encontré la fuente. En su lugar va el dato publicado de Keil et al. 2023 (4721 pacientes): tras el control 3D se corrigió algo en el mismo acto en el **22,3 %** de los tobillos y el **36,0 %** de los calcáneos.
> 3. **Se agregaron** los valores de referencia clásicos del espacio claro (Harper y Keller 1989) para que el estudiante sepa qué mirar en la mortaja.
> 4. **No se atribuye a AO Trauma** la exigencia de la mortaja: es la proyección estándar del tobillo. «Estación 4» queda como el nombre que le da el curso.
> 5. La rotación de **15–20°** y los valores del espacio claro siguen **por confirmar con el equipo clínico** (lista de [`../../rediseno_minijuegos.md`](../../rediseno_minijuegos.md), sección 2).
>
> **Duración:** ~4:10 minutos (la voz sintética es más pausada que la de HeyGen).
>
> **Fuente exacta de la narración:** [`scripts/provisional-videos/m4_v3.narration.json`](../../../scripts/provisional-videos/m4_v3.narration.json) (frase por frase, con lo que se lee y el subtítulo). Si cambia el texto, se cambia allí y aquí.

---

## Escenas

### Escena 0 — Portada (≈ 5 s, sin voz)
**Pantalla:** «Módulo 4 · Video 3» / «Tobillo: proyección de mortaja y control 3D».

### Escena 1 — El engaño de la AP simple
**Pantalla:** corte axial del tobillo visto desde arriba (maléolo interno, astrágalo y peroné detrás y por fuera, con la línea bimaleolar) entre el tubo y el detector; a la derecha, el «monitor» con la proyección: la sombra del peroné se monta sobre la tibia y el astrágalo (superposición resaltada en ámbar).
**Texto en pantalla:** «AP simple: el peroné se superpone a la tibia».
**Locución:**
> En este tercer video del módulo cuatro bajamos al tobillo. Aquí los huesos están cerca de la piel y se necesita poca radiación para atravesarlos, pero el tobillo esconde una trampa. En una proyección A P, anteroposterior, con el pie mirando al techo, el peroné queda detrás y por fuera de la tibia. Por eso su sombra se monta sobre la tibia y sobre el borde externo del astrágalo. Así no se ve completo el espacio entre el astrágalo y el maléolo externo, y una mortaja ensanchada puede pasar desapercibida.

### Escena 2 — La proyección de mortaja
**Pantalla:** la pierna gira hacia adentro en el corte axial con un arco de ángulo que sube de 0° a 15–20°; en el monitor, la superposición se reduce y se abre el espacio claro entre tibia, peroné y astrágalo.
**Texto en pantalla:** «Mortaja (Mortise View): rotación interna de 15° a 20°».
**Locución:**
> La solución es la proyección de mortaja. En inglés se llama Mortise View, por el encaje de carpintería al que se parece la articulación. Se logra girando la pierna del paciente hacia adentro, entre quince y veinte grados, hasta que la línea que une los dos maléolos quede paralela al detector. Si la pierna no se puede mover, se compensa girando el arco en C esos mismos grados. Con esa rotación, la sombra del peroné deja de tapar el astrágalo, y el espacio articular se ve como una línea continua y pareja: por dentro, arriba y por fuera.

### Escena 3 — Qué mirar en la mortaja
**Pantalla:** el monitor con la mortaja y tres medidas que aparecen una por una: espacio claro medial, espacio articular superior y espacio claro tibioperoneo.
**Texto en pantalla:** «Medial ≤ 4 mm, igual al superior · Tibioperoneo < 6 mm» y la fuente (Harper y Keller, 1989).
**Locución:**
> ¿Qué se revisa en esa imagen? Primero, el espacio claro medial, entre el maléolo interno y el astrágalo: como referencia, no debe pasar de cuatro milímetros ni ser mayor que el espacio de arriba. Segundo, que el espacio articular sea parejo en todo su recorrido. Y tercero, el espacio claro entre la tibia y el peroné: si supera los seis milímetros, hay que sospechar una lesión de la sindesmosis, los ligamentos que unen ambos huesos. Son valores de referencia clásicos: el cirujano los interpreta con el paciente y con el lado sano.

### Escena 4 — Puntería con láser (Shuler 2013)
**Pantalla:** el arco en C en líneas apunta al tobillo; la cruz del láser se posa entre los dos maléolos; aparecen las barras: total −19 %, rodilla −39 %, tobillo −29 %, cadera sin beneficio.
**Texto en pantalla:** «Láser en tobillo: −29 % de tiempo de fluoroscopia (Shuler et al., 2013)».
**Locución:**
> ¿Sirve aquí el puntero láser? Sí. Los maléolos se palpan con facilidad debajo de la piel, así que es fácil centrar la cruz del láser entre ellos antes del primer disparo. En el estudio de Shuler y colaboradores, de dos mil trece, el láser redujo el tiempo total de fluoroscopia en un diecinueve por ciento: treinta y nueve por ciento en la rodilla y veintinueve por ciento en el tobillo. También aumentó la probabilidad de obtener una imagen centrada en la rodilla y el tobillo. En la cadera, en cambio, no ayudó.

### Escena 5 — Control 3D con CBCT
**Pantalla:** el arco gira motorizado alrededor del tobillo (barrido de ~190°) con los obstáculos fuera del radio de giro; luego, tres cortes (axial, coronal, sagital) con un deslizador; en uno, la punta de un tornillo cruza la línea articular y se marca en ámbar. Cierra con las barras de Keil 2023: tobillo 22,3 %, calcáneo 36,0 %.
**Texto en pantalla:** «CBCT (Cone-Beam Computed Tomography): corregir antes de cerrar» y «Correcciones en el mismo acto tras el 3D: tobillo 22,3 % · calcáneo 36,0 % (Keil et al., 2023; 4721 pacientes)».
**Locución:**
> En las fracturas que llegan a la superficie de la articulación, como el pilón tibial o el calcáneo, la imagen plana puede engañar: un tornillo que parece bien en dos dimensiones puede estar dentro de la articulación. Por eso se usa el barrido C B C T, siglas en inglés de Cone-Beam Computed Tomography, o tomografía de haz cónico. El arco gira alrededor del tobillo, así que antes hay que despejar su recorrido de cables y soportes. En pocos minutos el equipo muestra cortes en los tres planos para revisar cada tornillo. En una serie de más de cuatro mil setecientos pacientes, publicada por Keil y colaboradores en dos mil veintitrés, el control en tres dimensiones llevó a corregir algo en el mismo acto en el veintidós por ciento de los tobillos y en el treinta y seis por ciento de los calcáneos. Mejor corregirlo antes de cerrar la piel que en una segunda cirugía.

### Escena 6 — Cierre y minijuego
**Pantalla:** los tres pasos del minijuego «Mortaja y Barrido 3D» numerados (es una secuencia): 1) girar el tobillo hasta abrir el espacio claro, 2) despejar el radio de giro, 3) recorrer los cortes y tocar el tornillo intraarticular. Al final, «Versión preliminar · narración sintética».
**Locución:**
> Ahora te toca a ti, en el minijuego Mortaja y Barrido tres D. Primero, gira el tobillo hasta que se abra el espacio claro. Después, despeja el recorrido del arco antes del barrido. Y por último, recorre los cortes y encuentra el tornillo que cruza la articulación... si es que lo hay. Nos vemos en el módulo cinco.

---

## Fuentes

| Dato | Fuente |
|---|---|
| Láser: −19 % total, −39 % rodilla, −29 % tobillo; mejor centrado en rodilla y tobillo; sin beneficio en cadera | Shuler et al., *J Orthop Trauma* 2013;27:e97–e102 ([Penn State](https://pure.psu.edu/en/publications/laser-targeting-with-c-arm-fluoroscopy-effect-on-image-acquisitio/)) |
| Corrección en el mismo acto tras el 3D: 19,1 % global, 22,3 % tobillo, 36,0 % calcáneo (4721 pacientes) | Keil et al., *Eur J Trauma Emerg Surg* 2023;49:373–381 ([PMC9925545](https://pmc.ncbi.nlm.nih.gov/articles/PMC9925545/)) |
| Espacio claro medial ≤ 4 mm; espacio claro tibioperoneo < 6 mm | Harper y Keller, *Foot Ankle* 1989 (valores de referencia clásicos; por confirmar con el equipo clínico) |
| Mortaja a 15–20° de rotación interna | Estándar de enseñanza; por confirmar con el equipo clínico |
