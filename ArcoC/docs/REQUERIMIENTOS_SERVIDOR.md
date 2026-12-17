# Requerimientos del servidor para el piloto

Qué contratar para poner C-Arm Master en producción: servidor, dominio y correo. También explica cuántas personas aguanta ese servidor y qué necesita cada estudiante.

Las cifras se midieron el 17 de diciembre de 2026, no se estimaron. El ensayo del montaje en GitHub montó la plataforma completa en dos Ubuntu limpios, uno x86_64 y otro ARM64. Luego puso a una promoción de 15 estudiantes a usarla a la vez, y después a 60. Cada uno activó su cuenta, cargó el simulador y vio video durante un minuto. Los tamaños del contenido salen de los archivos reales. Este documento reemplaza la sección 7 de DOCUMENTATION.md del 24 de noviembre, escrita cuando solo existía el módulo 1.

**Supuesto del piloto:** promociones de **15 estudiantes**, con hasta **4 promociones activas a la vez**, es decir, hasta **60 personas** que pueden coincidir en la plataforma. Si las promociones crecen, la sección 5 dice cuándo cambiar de servidor.

## 1. Qué contratar

| Qué | Para el piloto |
| :--- | :--- |
| **Servidor** | VPS con **2 vCPU, 4 GB de RAM y 50 GB de disco SSD**, Ubuntu 24.04 LTS, x86_64 o ARM64 (las dos se probaron). IP pública fija, acceso root por SSH, disco cifrado y **1 TB de tráfico al mes** o más. Detalle en la sección 3. |
| **Dominio** | Uno propio o un subdominio (p. ej. `cursos.midominio.com`) con acceso a su DNS. Sección 6. |
| **Correo transaccional** | Un proveedor SMTP con plan gratuito o de entrada: el piloto envía menos de 1.000 correos al mes. Sección 7. |
| **Copias fuera del servidor** | Un lugar para la copia diaria de los respaldos (almacenamiento de objetos del proveedor u otro servidor). Unos pocos GB. |
| **Monitor de disponibilidad** | Uno gratuito que consulte `https://<dominio>/health` cada 5 minutos y avise por correo. |

Con eso cabe el piloto con holgura: en la carga de 60 personas, la plataforma completa usó **250 MB de memoria** y respondió sin errores.

## 2. Cómo se calculó

### 2.1 El contenido

| Contenido | Medida | Se descarga |
| :--- | :--- | :--- |
| 15 videos (3 por módulo) | 50 minutos en total, 725 MB hoy. Entre 0,4 y 4,2 Mbps cada uno. | Cada vez que se ve |
| Los mismos videos, versión final | Hasta unos **1,5 GB**. Hoy cuatro videos son provisionales y livianos (m4_v3 y m5_v1 a m5_v3, a 0,4 Mbps). Si sus versiones finales salen a 4 Mbps, como los del módulo 1, el total sube. | Cada vez que se ve |
| Simulador (los 15 minijuegos) | 7,8 MB comprimido | Una vez por equipo; el navegador lo guarda |
| Reconocimiento facial | 6,8 MB | Una vez por equipo |
| Imágenes y lecturas en PDF | 27 MB | Según lo que se abra |

**Tráfico por estudiante que termina el curso:** entre 1 y 2,5 GB, contando que vuelve a ver parte de los videos. **Por promoción de 15:** entre 17 y 35 GB. Incluso con 8 promociones en un mes son menos de 300 GB.

### 2.2 El consumo medido

La prueba de carga (`scripts/ensayo-montaje/carga-promocion.mjs`) hace lo que haría el grupo en clase:

1. Todos activan su cuenta en el mismo segundo.
2. Todos cargan el simulador y abren la conexión de la supervisión del examen.
3. Durante un minuto, cada uno ve video a 4 Mbps (el más pesado del curso), guarda su posición cada 10 s y consulta su avance.

Pasa por Caddy y HTTPS, como en producción. Resultados en x86_64; ARM64 dio cifras parecidas:

| | 15 estudiantes | 60 estudiantes |
| :--- | :--- | :--- |
| Solicitudes en el minuto | 1.155, ninguna con error ni rechazada | 4.620, ninguna con error ni rechazada |
| Video: espera por tramo (típica / p95) | 3 ms / 8 ms | 3 ms / 9 ms |
| Avance del estudiante (típica / p95) | 6 ms / 11 ms | 7 ms / 16 ms |
| Simulador: archivo del build (típica / p95) | 17 ms / 84 ms | 69 ms / 198 ms |
| Activar la cuenta (típica / el último) | 0,3 s / 0,5 s | 1,0 s / 2,0 s |
| Memoria de la plataforma (máx.) | 210 MB | 250 MB |
| CPU (máx., en núcleos) | 0,9 | 2,5, casi todo en la activación |

| Memoria por servicio | En reposo | 60 estudiantes |
| :--- | ---: | ---: |
| backend (API y supervisión) | 61 MB | 100 MB |
| postgres (base de datos) | 48 MB | 69 MB |
| frontend (páginas) | 42 MB | 42 MB |
| caddy (HTTPS, videos y simulador) | 18–25 MB | 36–40 MB |

**Lo que pesa es activar la cuenta, a propósito.** Cada contraseña se guarda con un cálculo lento (bcrypt) para que no se pueda adivinar. Un grupo que activa en el mismo segundo hace fila: unos 70 ms por persona en cada hilo de contraseñas. El servidor usa un hilo por cada 2 vCPU, hasta 4 hilos. El ensayo corrió en servidores de GitHub de 4 vCPU, con 2 hilos. En el servidor del piloto, de 2 vCPU, habrá un hilo: el último de una promoción de 15 entra en ~1 s, y el último de 60 en ~4 s. Ver el curso, en cambio, casi no gasta: la API y los videos responden en milisegundos.

**Una corrección que salió de esta medición.** La primera corrida mostró que las 60 activaciones terminaban todas juntas a los 2,2 s. Los hilos de contraseñas se turnaban entre todos los trabajos pendientes en vez de atenderlos en orden. Desde el 17 de diciembre atienden en orden de llegada: la espera típica bajó a la mitad (0,62 → 0,28 s con 15; 2,27 → 0,99 s con 60).

**Compilar la plataforma** (primer arranque y cada actualización) usa 1 GB de memoria por encima de lo normal durante unos minutos. Por eso se crea un swap de 4 GB (paso 2 de la guía de montaje).

## 3. El servidor

| | Piloto (hasta 4 promociones de 15 a la vez) | Si el piloto crece (sección 5) |
| :--- | :--- | :--- |
| **CPU** | 2 vCPU | 4 vCPU |
| **RAM** | 4 GB, más 4 GB de swap | 8 GB |
| **Disco** | 50 GB SSD, cifrado | 80 GB NVMe, cifrado |
| **Tráfico mensual incluido** | 1 TB | 2–3 TB |
| **Velocidad del puerto** | 250 Mbps reales o más (ver «Ancho de banda») | 1 Gbps |
| **Sistema** | Ubuntu 24.04 LTS, x86_64 o ARM64 | Igual |
| **Red** | IPv4 fija; IPv6 opcional | Igual |
| **Ubicación** | Latencia baja desde Colombia, por debajo de 100 ms: EE. UU. Este o Sur, o São Paulo | Igual |
| **Respaldos del proveedor** | Snapshots semanales (además de los respaldos diarios de la plataforma) | Diarios |

**Disco: en qué se va**

| Uso | Espacio |
| :--- | ---: |
| Ubuntu, Docker y herramientas | ~6 GB |
| Imágenes de la plataforma en marcha | ~1 GB |
| Imágenes viejas y caché tras una actualización, hasta limpiarlas ([GUIA_DEL_SERVIDOR.md](../GUIA_DEL_SERVIDOR.md), sección 3) | ~4 GB |
| Videos y simulador (dos versiones durante un cambio) | ~3 GB |
| Base de datos: 10 MB con 77 estudiantes en el ensayo; crece con los registros de la supervisión, que se guardan un año | < 1 GB en el piloto |
| Respaldos cifrados (14 días) | < 1 GB |
| Registros (Docker: 200 MB como máximo; Caddy: 30 días de accesos) | ~2 GB |
| Swap | 4 GB |
| **Total** | **~22 GB**: 50 GB deja margen para el contenido nuevo y los imprevistos |

**Ancho de banda.** Cada persona viendo video usa hasta 4,2 Mbps. Una promoción completa viendo video a la vez son unos **65 Mbps**, y cuatro, unos **250 Mbps**. Al empezar una clase, 15 personas cargando el simulador piden 120 MB juntos: con 100 Mbps tarda unos 10 segundos. Algunos planes económicos anuncian 1 Gbps pero lo limitan en la práctica; pregunta la velocidad sostenida (sección 8). Con un puerto real de 100 Mbps, el tope es de unas **25 personas viendo video a la vez**.

**Disco cifrado.** La base guarda el descriptor facial de cada estudiante que lo autoriza, un dato biométrico y sensible según la Ley 1581 de 2012. El disco y los snapshots del proveedor deben ir cifrados. Los respaldos de la plataforma ya salen cifrados.

**Ejemplos de planes con esa forma** (verifica precio, región y condiciones al contratar):

- Hetzner: CPX21 (x86_64) o CAX11 (ARM64);
- DigitalOcean: Basic de 4 GB;
- Vultr: Cloud Compute de 4 GB;
- Akamai/Linode: Shared de 4 GB;
- AWS: Lightsail de 4 GB.

El hosting compartido (cPanel, PHP) no sirve; ver la sección 9.

## 4. Límites para los usuarios

### 4.1 Lo que aguanta el servidor del piloto

| | Límite | De dónde sale |
| :--- | :--- | :--- |
| **Promociones activas a la vez** | **4 de 15 (60 personas)** | La carga de 60 pasó sin errores, con el curso respondiendo en milisegundos |
| **Activar la cuenta en el mismo minuto** | 60 personas; la última espera ~4 s en 2 vCPU | Sección 2.2 |
| **Personas viendo video a la vez** | 60 con un puerto de 250 Mbps; **25** si el puerto es de 100 Mbps | 4,2 Mbps por persona |
| **Exámenes a la vez** | Una promoción completa (15) sin problema. Cada examen manda un aviso pequeño cada 3 s, y el reconocimiento facial corre en el equipo del estudiante, no en el servidor. | La conexión de la supervisión respondió en < 15 ms con 60 |
| **Estudiantes matriculados en total** | Sin límite práctico: la base pesaba 10 MB con 77 | Lo que cuenta es cuántos coinciden a la vez |
| **Promociones por coordinador** | 50 | Regla de la plataforma |

Más allá de esto no hay un tope duro: la plataforma no rechaza a la persona 61. Responde más lento, y antes que la CPU se agota el ancho de banda del video.

### 4.2 Lo que la plataforma limita a cada persona

Son protecciones contra el abuso. El uso normal queda muy por debajo: en la prueba de carga, cada estudiante consultó su avance 6 veces por minuto, 90 cada 15 minutos, y no se rechazó ninguna solicitud.

| Qué | Límite |
| :--- | :--- |
| Sesión | Dura 12 horas; después se vuelve a iniciar sesión |
| Solicitudes a la API | 300 cada 15 minutos por estudiante con sesión |
| Guardar la posición del video | 360 cada 15 minutos (el reproductor guarda cada 10 s, unas 90) |
| Inicio de sesión fallido | 10 cada 15 minutos por persona; 100 por red, para que un grupo detrás del mismo internet de un hospital no se bloquee entre sí |
| «¿Olvidaste tu contraseña?» | 3 enlaces cada 15 minutos a un mismo correo |
| Sin sesión, desde una misma red | 1.000 solicitudes cada 15 minutos; 300 aperturas de enlaces de activación o recuperación |
| Examen | 3 intentos (más los que conceda el administrador tras una revisión), 10 preguntas, 30 minutos |

Quien pasa un límite recibe un mensaje en español; los del inicio de sesión y de los enlaces dicen cuánto esperar (15 minutos).

### 4.3 Lo que necesita el equipo de cada estudiante

| | Requisito |
| :--- | :--- |
| **Navegador** | Chrome, Edge, Firefox o Safari actualizado, con WebGL 2 y WebAssembly (los actuales los traen) y cookies activas |
| **Internet** | 5 Mbps o más para ver los videos sin cortes. El simulador descarga 7,8 MB la primera vez. |
| **Cámara** | Para el examen con supervisión. Quien no autoriza el reconocimiento facial presenta el examen por videollamada (sin cámara en la plataforma). |
| **Minijuegos** | Mejor en un computador o una tableta. En un teléfono funcionan en diseño compacto, horizontal y con pantalla completa; la plataforma avisa antes de empezar si el lado corto de la pantalla mide menos de 500 px. |
| **Memoria del equipo** | El simulador usa unos 170 MB (115 MB del juego y 55 MB de la página). Cualquier computador sirve. En teléfonos de gama baja, el navegador podría cerrar la pestaña: **la prueba en equipos reales sigue pendiente**. |

## 5. Cuándo cambiar a un servidor más grande

Pasa a 4 vCPU y 8 GB si ocurre cualquiera de estas. En la mayoría de los proveedores, subir de plan tarda minutos y no exige montar de nuevo (pregúntalo al contratar):

- más de 4 promociones activas a la vez, o promociones de más de 30 personas;
- el monitor del proveedor muestra la CPU por encima del 70 % durante las clases;
- el registro muestra «Solicitud lenta» con frecuencia ([GUIA_DEL_SERVIDOR.md](../GUIA_DEL_SERVIDOR.md), sección 5);
- el tráfico del mes se acerca al incluido en el plan.

**Más de unas 150 personas a la vez** ya no es cuestión de un servidor más grande. Los videos tendrían que salir de un CDN, y eso exige cambios en el código: hoy los sirve la plataforma tras comprobar la sesión. La plataforma corre en un solo servidor y un solo proceso de backend (la supervisión del examen y las sesiones de los medios viven en su memoria), así que no se puede repartir en varios.

## 6. Dominio y DNS

| | Requisito |
| :--- | :--- |
| **Dominio** | Uno propio (`.co`, `.com`) o un subdominio institucional (p. ej. `cursos.institucion.edu.co`), con renovación automática y verificación en dos pasos en el registrador |
| **DNS** | Que deje crear registros A, AAAA, CNAME, TXT y CAA |
| **HTTPS** | Lo pone Caddy solo, con Let's Encrypt. Sin HTTPS el navegador no deja usar la cámara del examen. |
| **Un solo dominio** | La plataforma, la API y la supervisión van en el mismo dominio: la sesión es una cookie que comparten |

Si el dominio es institucional, el área de TI debe crear también los registros SPF, DKIM y DMARC del correo.

## 7. Correo transaccional

**Volumen del piloto.**

- Por estudiante, entre 5 y 10 correos en todo el curso: bienvenida, recuperación de contraseña, recordatorios, refuerzos y aviso de la videollamada.
- Por promoción de 15, unos 150, la mayoría en la semana de la matrícula.
- Además, el resumen diario del administrador: unos 30 al mes.
- Con 4 promociones al mes son menos de 700 correos. Un plan gratuito o de entrada alcanza.

| | Requisito |
| :--- | :--- |
| **Envío** | SMTP con usuario y contraseña, por el puerto 587 (STARTTLS) o 465 (TLS) |
| **Autenticación del dominio** | SPF, DKIM y DMARC (`p=none` al principio) del dominio del remitente |
| **Remitente** | `no-reply@` del dominio propio, verificado en el proveedor |
| **Ritmo** | 60 correos en pocos minutos, para matricular varias promociones de una vez con un CSV |
| **Entregabilidad** | Buena reputación hacia Microsoft 365 y Google Workspace: hospitales y universidades los usan |
| **Cumplimiento** | Acuerdo de tratamiento de datos y país de los datos conocido: va en la política de datos (`LEGAL_EMAIL_PROVIDER`) |

**Proveedores que suelen cumplirlo:** Amazon SES, Brevo, Postmark, Mailgun, SendGrid o Resend. Microsoft 365 y Google Workspace no convienen: restringen el SMTP con contraseña y tienen límites diarios bajos.

## 8. Preguntas para el proveedor del servidor

- ¿Permite Docker y procesos permanentes con WebSockets?
- ¿Cuánto tráfico mensual incluye y cuánto cuesta el excedente? ¿Qué **velocidad sostenida** tiene el puerto, no solo la anunciada?
- ¿Permite conexiones salientes a los puertos 587 y 465, para el correo? Algunos las bloquean en cuentas nuevas y hay que pedir el desbloqueo.
- ¿El disco y los snapshots van cifrados?
- ¿En qué país están los datos? ¿Firma un acuerdo de tratamiento de datos? Va en la política de datos (`LEGAL_HOSTING_PROVIDER`).
- ¿Se puede subir de plan (más CPU y RAM) sin migrar?
- ¿Qué soporte da: idioma, horario y canales?

## 9. Lo que no sirve

- **Hosting compartido** (cPanel, PHP) o solo de archivos estáticos: la plataforma necesita procesos Node.js permanentes, WebSockets y Docker.
- **Servidores con menos de 2 GB de RAM:** la plataforma corre, pero compilar las actualizaciones se vuelve lento o se corta.
- **Proveedores que bloquean el correo saliente** sin opción de desbloqueo.
- **Sin acuerdo de tratamiento de datos:** la Ley 1581 lo exige para el dato biométrico.

## 10. Lo que esta medición no cubre

- **El hardware.** Los servidores de GitHub tienen 4 vCPU y 16 GB; el del piloto tendrá 2 vCPU y 4 GB. La memoria medida no cambia. La activación en grupo será el doble de lenta (sección 2.2).
- **La red.** Todo pasó dentro del mismo servidor, sin internet de por medio. El ancho de banda de la sección 3 está calculado, no medido.
- **Los medios.** Los videos de la prueba pesan 1 MB: se midió el patrón de las solicitudes, no un video de 4 minutos completo.
- **El examen completo.** No se simuló el examen con la cámara; sí la conexión de la supervisión, que es lo que llega al servidor.
- **Los equipos de los estudiantes,** en especial teléfonos de gama baja con los minijuegos. Esa prueba sigue pendiente.

Para repetir la medición: GitHub → Actions → **Ensayo del montaje** → *Run workflow*. El grupo «Carga: una promoción de 15 y cuatro a la vez (60)» del registro trae las tablas y el consumo de cada servicio. El ensayo falla si hay errores o solicitudes rechazadas, si el uso del curso pasa de 1 s en el p95 o si un grupo tarda más de 5 s en activar su cuenta.
