# GUION PROVISIONAL — MÓDULO 5, VIDEO 3 (`m5_v3`): Columna Vertebral y Cierre del Curso

> **Qué es este archivo.** Es el guion del video **provisional** del `m5_v3`, hecho sin HeyGen (2026-12-14) para mostrar el curso completo a inversores mientras se consigue el financiamiento. **No reemplaza** al guion de producción: el prompt para HeyGen con la Dra. Nova sigue en [`../guion_modulo_5.md`](../guion_modulo_5.md), sección «VIDEO 3», y cuando se produzca ese video este provisional se retira.
>
> **Cómo se hizo el video:** igual que el [`m4_v3` provisional](guion_m4_v3_provisional.md): animaciones generadas por código (canvas grabado cuadro a cuadro con el Chromium de Playwright), voz sintética en español con [Piper](https://github.com/rhasspy/piper), montaje con FFmpeg a 1920×1080 y 30 cuadros por segundo, y `scripts/prepare-module-videos.ps1` para la versión web. **Sin presentadora.** Lleva el rótulo «Versión preliminar».
>
> **Diferencias con el guion de HeyGen (por rigor):**
> 1. **Dosimetría de Lee et al. 2012 sin exagerar.** Se dice lo que trae el resumen: estudio con maniquí; entre los órganos sensibles del cirujano, la mama recibió la mayor dosis dispersa y las gónadas la menor; el haz directo fue al menos 20 veces la dispersa; el protector de tiroides y girar la cabeza redujeron la dosis en tiroides y ojos; la dispersión bajó con la distancia. Sin «90°» ni porcentajes.
> 2. **Se ordenaron las ideas de la AP verdadera:** platillos en una sola línea, espinosa equidistante de los pedículos y qué hacer si se corre (ajustar el arco).
> 3. **Cierre:** «certificado» en vez de «diploma verificable» (la plataforma permite verificar el certificado, pero el video no lo detalla) y 90 % como nota mínima (`EXAM_PASS_SCORE_PERCENT`).
>
> **Fuente exacta de la narración:** [`scripts/provisional-videos/m5_v3.narration.json`](../../../scripts/provisional-videos/m5_v3.narration.json) (frase por frase, con lo que se lee y el subtítulo). Si cambia el texto, se cambia allí y aquí.
>
> **Duración:** ~3:55 minutos (la voz sintética es más pausada que la de HeyGen).

---

## Escenas

### Escena 0 — Portada (≈ 5 s, sin voz)
**Pantalla:** «Módulo 5 · Video 3» / «Columna vertebral» / «Paralelaje, dosis, control 3D y cierre del curso», con el monitor de la vértebra pasando de platillos dobles a una línea.

### Escena 1 — Columna: el efecto de paralelaje
**Pantalla:** Primero, «Unos milímetros de desvío pueden comprometer la médula o una raíz». Luego el haz en cono del tubo al detector con la columna de perfil; la vértebra que se opera (ámbar) empieza cerca del borde, con sus rayos en diagonal, y se desplaza al centro. A la derecha, el monitor: los platillos dobles se vuelven una sola línea.
**Locución:**
> Llegamos al último video del curso, con el territorio más delicado: la columna vertebral. Aquí, unos milímetros de desvío en un tornillo pedicular pueden comprometer la médula o una raíz nerviosa. Recuerda el efecto de paralelaje: los rayos salen del tubo abriéndose en cono, y solo los del centro atraviesan la vértebra de frente. Si la vértebra queda en el borde de la imagen, los rayos la cruzan en diagonal y sus platillos se ven dobles. Por eso, la vértebra que se opera va siempre al centro de la imagen.

### Escena 2 — AP verdadera y lateral cervicotorácica
**Pantalla:** Monitor en AP con la lista: platillos en una línea (✓), espinosa en el centro entre los pedículos (✓, con las distancias marcadas), y la espinosa que se corre cuando la vértebra rota hasta que se ajusta el arco. Después, la lateral de C5 a T2: la sombra de los hombros tapa C7–T1 y baja con la tracción.
**Locución:**
> En una AP verdadera, cada platillo, el superior y el inferior, se ve como una sola línea nítida. Y la apófisis espinosa queda en el centro, a igual distancia de los dos pedículos. Si la espinosa se corre hacia un lado, la vértebra se ve rotada: se ajusta el arco antes de seguir. En la lateral de la unión cervicotorácica, entre la séptima vértebra cervical y la primera torácica, los hombros tapan el hueso. Suele hacer falta una tracción suave de los hombros hacia los pies para despejarla.

### Escena 3 — Dosis en columna (Lee et al., Spine 2012)
**Pantalla:** Silueta del cirujano con marcas: mama (la que más dispersión recibe) y gónadas (la que menos); después ojos y tiroides, el protector de tiroides y la cabeza que gira al disparar. A la derecha: «≥ 20 ×» (haz directo frente a dispersa), las dos medidas sin costo y «más distancia, menos dispersión», con la fuente.
**Locución:**
> En columna, la lateral atraviesa mucho tejido y se dispara a menudo, así que la radiación dispersa es alta. Lee y colaboradores, en la revista Spine, en 2012, midieron esa dispersión con un maniquí sobre la mesa de operaciones. De los órganos sensibles del cirujano, la mama fue la que más dosis dispersa recibió, y las gónadas, las que menos. La dosis del haz directo fue al menos 20 veces mayor que la dispersa: por eso las manos nunca entran en el haz. Y dos medidas sin costo redujeron la dosis en tiroides y ojos: el protector de tiroides, y girar la cabeza hacia el lado contrario al paciente en el momento del disparo. La distancia también protege: la dispersión bajó al alejarse del paciente.

### Escena 4 — Control 3D de los tornillos pediculares
**Pantalla:** Un anillo gira alrededor del paciente (CBCT / O-Arm). Luego un corte axial de la vértebra con dos tornillos pediculares: uno rompe la pared interna del pedículo hacia el canal (ámbar) y se corrige («Corregido antes de cerrar»).
**Locución:**
> Por esa exigencia milimétrica, en las cirugías complejas de columna se usan imágenes en tres dimensiones. Puede ser un arco con tomografía de haz cónico, CBCT por su sigla en inglés, o un sistema O-Arm, un anillo cerrado que gira alrededor del paciente. En el corte axial se revisa cada tornillo: debe ir por dentro del pedículo, sin romper su pared interna hacia el canal medular. Si uno la rompe, se corrige antes de cerrar la herida.

### Escena 5 — El recorrido del curso
**Pantalla:** Las cinco tarjetas de los módulos se encienden con la narración y terminan en dorado: «Cuidar al paciente y a los compañeros que trabajan a su lado».
**Locución:**
> Colegas de todo el equipo quirúrgico: han recorrido el curso completo. Desde la física de la radiación y los pilares S.E.R., seguridad, eficiencia y responsabilidad, pasando por la dosis y la protección, y por la consola y los movimientos del arco, hasta las proyecciones de pelvis, miembro inferior, miembro superior y columna. Dominar el arco en C es cuidar al paciente y a los compañeros que trabajan a su lado.

### Escena 6 — Lo que sigue
**Pantalla:** Los tres pasos del minijuego «Desafío Espinal» (paralelaje, giro de cabeza, corte axial), «Examen final: 90 % para obtener el certificado» y «Mucho éxito, y nos vemos en el quirófano».
**Locución:**
> Para cerrar la parte práctica, entra al último minijuego, Desafío Espinal. Vas a centrar la vértebra hasta que los platillos se vean como una sola línea, sostener el giro de cabeza mientras disparas la lateral, y tocar en el corte axial el tornillo que entra al canal. Al terminarlo se abre el examen final: necesitas un 90 % para obtener tu certificado. Mucho éxito, y nos vemos en el quirófano.

---

## Fuentes

| Dato | Fuente |
|---|---|
| Paralelaje; AP verdadera con platillos en una línea y espinosa equidistante; tracción de hombros para C7–T1 | Técnica fluoroscópica estándar (cualitativo) |
| Mama con la mayor dispersión y gónadas la menor; haz directo ≥ 20 veces la dispersa; protector de tiroides y giro de cabeza reducen dosis en tiroides y ojos; menos dispersión con la distancia | Lee et al., *Spine* 2012;37:1240–1244 ([QxMD](https://www.qxmd.com/r/22198350)); estudio con maniquí |
| Nota mínima del examen: 90 % | `server/config/examRules.js` (`EXAM_PASS_SCORE_PERCENT`) |
