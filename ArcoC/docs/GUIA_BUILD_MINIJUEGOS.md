# Guía del build de los minijuegos por separado

Los 15 minijuegos corren en un build WebGL de Unity, el «simulador». No va en git ni en las imágenes de Docker: es una carpeta, `webgl/`, que la plataforma sirve tal cual. Esta guía es para cuando el build se hace aparte, en otro equipo o en otro momento, y hay que juntarlo con la plataforma:

- **A.** Hacer el build y empaquetarlo, en el equipo que tiene Unity.
- **B.** Juntarlo con la plataforma en tu equipo, para probarlo antes de subirlo.
- **C.** Juntarlo en el servidor, el día del montaje o en una actualización.
- **D.** Volver al build anterior si algo sale mal.

Cada parte termina con una comprobación. Si alguna falla, no sigas: el Anexo dice qué hacer.

## Lo que hay que saber antes

**Un build y una plataforma van en pareja.** La plataforma le dice al simulador qué minijuego abrir y recibe el puntaje con un protocolo que cambia con el código. Un build hecho con otra versión puede abrir un juego distinto o no entregar el puntaje. Por eso el build se hace **desde el mismo commit** que la plataforma que lo va a servir, y el paquete lleva ese commit en el nombre.

**Solo el build de producción.** Unity tiene dos menús:

| Menú en Unity | Carpeta que crea | ¿Va al servidor? |
| :--- | :--- | :--- |
| **CArm → Build WebGL para ArcoC** | `ArcoC/client/public/webgl` | **Sí.** Comprimido con Brotli, sin herramientas de prueba. |
| CArm → Build WebGL de desarrollo (Profiler) | `Simulador_ArcoEnC_M01/Builds/WebGL-Dev` | **Nunca.** Trae atajos para las pruebas automáticas que permiten jugar sin jugar. |

**Cómo es un build completo.** Cinco archivos; los de `Build/` llevan en el nombre un *hash* de su contenido, distinto en cada build:

```
webgl/
├── index.html
└── Build/
    ├── <hash>.loader.js
    ├── <hash>.framework.js.unityweb
    ├── <hash>.data.unityweb
    └── <hash>.wasm.unityweb
```

Pesa unos 8 MB. El build de hoy (14 de diciembre de 2026) trae los 15 minijuegos.

**El revisor.** `scripts/revisar-build-simulador.mjs` revisa una carpeta de build sin abrir Unity:

- que estén los cinco archivos;
- que sea el de producción;
- que los archivos no estén dañados;
- que traiga todos los minijuegos que la plataforma da por listos (`ready: true` en `server/config/simulatorCatalog.js`).

Solo necesita Node.js 20 o más nuevo, sin `npm install`. Con `--sumas` escribe además `SHA256SUMS`, con la huella de cada archivo, para confirmar después que la copia llegó entera.

## A. Hacer el build y empaquetarlo (equipo con Unity)

**Lo que necesita ese equipo:**

- Unity **6000.6.10f1** con el módulo **Web Build Support**, y una licencia activa (Unity Hub → Preferencias → Licencias).
- El repositorio clonado, con las carpetas `ArcoC` y `Simulador_ArcoEnC_M01` lado a lado, como en git.
- Git y Node.js.

**1. Ponerte en el commit de la plataforma.** El que se va a desplegar, normalmente el último de `main`. En PowerShell:

```powershell
cd C:\Oscar\Aplicativo\elearning-api
git checkout main
git pull
git status
git log -1 --format="%h %ad %s" --date=short
```

`git status` debe decir que no hay cambios. Anota el código corto del commit (por ejemplo `c40963f`): va en el nombre del paquete.

**2. Compilar.** Abre `Simulador_ArcoEnC_M01` en Unity y usa el menú **CArm → Build WebGL para ArcoC**. O, sin abrir Unity, con Unity cerrado:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.10f1\Editor\Unity.exe" -batchmode -nographics -quit `
  -projectPath .\Simulador_ArcoEnC_M01 -buildTarget WebGL `
  -executeMethod CArmSimulator.EditorTools.ArcoCWebGLBuilder.BuildBatch -logFile build.log
```

Tarda varios minutos. Al terminar, `build.log` debe decir que el build salió bien. Si dice «No valid Unity Editor license found», falta activar la licencia; el build anterior queda intacto.

**3. Revisar y sacar las huellas:**

```powershell
cd C:\Oscar\Aplicativo\elearning-api\ArcoC
node scripts\revisar-build-simulador.mjs client\public\webgl --sumas
```

Debe terminar con tres líneas ✅:

```
✅ Build de producción completo (5 archivos, 7.8 MB de descarga, …)
✅ Trae los 15 minijuegos que la plataforma da por listos (15 en el build)
✅ SHA256SUMS escrito con 5 archivos: …
```

**4. Empaquetar.** Con el `tar` que trae Windows. El nombre lleva la fecha y el commit del paso 1:

```powershell
tar -czf simulador-2026-12-17-c40963f.tar.gz -C client\public webgl
Get-FileHash simulador-2026-12-17-c40963f.tar.gz
```

Anota el `Hash` que muestra `Get-FileHash`: es la huella del paquete. Manda el paquete y la huella por separado; por ejemplo, el paquete por la nube y la huella en un mensaje.

- [ ] El revisor dio tres ✅.
- [ ] El paquete se llama `simulador-<fecha>-<commit>.tar.gz` y tienes anotada su huella.

## B. Juntarlo con la plataforma en tu equipo

Antes de subirlo, pruébalo con la plataforma en tu equipo. Si el build se hizo en este mismo equipo, ya está en `client\public\webgl` y puedes ir al punto 3.

**1. Confirmar la huella del paquete:**

```powershell
Get-FileHash C:\Users\<tu usuario>\Downloads\simulador-2026-12-17-c40963f.tar.gz
```

Debe ser la misma que anotó quien hizo el build. Si no lo es, el paquete se dañó al copiarlo: pídelo otra vez.

**2. Cambiar el build.** Borra el anterior entero y extrae el nuevo. Copiar encima dejaría los archivos del build viejo, que tienen otros nombres:

```powershell
cd C:\Oscar\Aplicativo\elearning-api\ArcoC
Remove-Item -Recurse -Force client\public\webgl
tar -xzf C:\Users\<tu usuario>\Downloads\simulador-2026-12-17-c40963f.tar.gz -C client\public
node scripts\revisar-build-simulador.mjs client\public\webgl
```

El revisor debe dar dos ✅. Si dice que faltan minijuegos, tu plataforma da por listo un juego que ese build no trae: el build es de otro commit.

**3. Probarlo en el navegador.** Arranca la plataforma como siempre (`npm run dev`), entra con un estudiante de prueba y abre la práctica libre de un minijuego de cada módulo. Cada uno debe cargar, dejarse jugar y mostrar su resultado al final.

**4. Prueba automática (opcional).** Una prueba de la suite 19 abre el build real dentro de la plataforma y comprueba que Unity arranca y se entiende con ella:

```powershell
npm run test:sqlite -- tests/e2e/19-module1-simulator-integration.test.js -g "Build WebGL real"
```

- [ ] Los cinco minijuegos que abriste cargan y muestran su resultado.

## C. Juntarlo en el servidor

En el servidor, el simulador vive en `media/webgl` y Caddy lo entrega directo desde ahí. Cambiarlo no exige reiniciar nada.

**El día del montaje:** este proceso reemplaza el `scp -r client\public\webgl …` del paso 6 de la [guía de montaje](GUIA_DE_MONTAJE.md). Los videos se suben igual que en esa guía.

**En una actualización** que además trae cambios de la plataforma (minijuegos nuevos con `ready: true`, por ejemplo): primero cambia el build, después actualiza la plataforma ([GUIA_DEL_SERVIDOR.md](../GUIA_DEL_SERVIDOR.md), sección 3). Un build que trae un juego de más no molesta; una plataforma que ofrece un juego que el build no tiene, sí.

**1. Subir el paquete.** En PowerShell, en tu equipo (cambia la IP por la de tu servidor):

```powershell
scp C:\Users\<tu usuario>\Downloads\simulador-2026-12-17-c40963f.tar.gz root@203.0.113.10:/opt/carm/elearning-api/ArcoC/media/
```

**2. Cambiar el build.** Por SSH, en el servidor:

```bash
cd /opt/carm/elearning-api/ArcoC/media
sha256sum simulador-2026-12-17-c40963f.tar.gz
```

La huella debe ser la anotada, en minúsculas. Si coincide:

```bash
rm -rf webgl.nuevo webgl.anterior
mkdir webgl.nuevo
tar -xzf simulador-2026-12-17-c40963f.tar.gz -C webgl.nuevo
(cd webgl.nuevo/webgl && sha256sum -c SHA256SUMS)
```

Las cinco líneas deben decir `OK`. Entonces haz el cambio:

```bash
[ -d webgl ] && mv webgl webgl.anterior
mv webgl.nuevo/webgl webgl
rmdir webgl.nuevo
```

El build anterior queda en `webgl.anterior` para volver a él (parte D). Entre los dos `mv` pasa menos de un segundo. Aun así, quien tenga un minijuego abierto en ese momento no pierde su partida, pero si lo recarga ve el build nuevo.

**3. Revisar:**

```bash
cd /opt/carm/elearning-api/ArcoC
./deploy/revisar-servidor.sh despues
```

Debe decir «Sin fallas». La revisión comprueba que el build sea el de producción, que no le falten archivos y que Caddy lo vea.

**4. Probar en el navegador.** Con el estudiante de prueba, abre la práctica libre de un minijuego de cada módulo, desde un computador y desde un teléfono. Si el navegador muestra el build anterior, recarga con Ctrl+F5.

**5. Ordenar.** Cuando el build nuevo ya funcione (puede ser al día siguiente), borra el paquete y el build anterior:

```bash
cd /opt/carm/elearning-api/ArcoC/media
rm -f simulador-*.tar.gz
rm -rf webgl.anterior
```

Guarda una copia del paquete fuera del servidor, junto a los videos originales: el respaldo diario solo cubre la base de datos.

- [ ] `sha256sum -c` dio `OK` en los cinco archivos.
- [ ] La revisión dice «Sin fallas».
- [ ] Los minijuegos cargan en computador y teléfono.

## D. Volver al build anterior

Si el build nuevo falla y `webgl.anterior` todavía existe:

```bash
cd /opt/carm/elearning-api/ArcoC/media
mv webgl webgl.fallido
mv webgl.anterior webgl
cd .. && ./deploy/revisar-servidor.sh despues
```

Si también actualizaste la plataforma y el build anterior no trae algún juego nuevo, vuelve también a la versión anterior de la plataforma ([GUIA_DEL_SERVIDOR.md](../GUIA_DEL_SERVIDOR.md), sección 3) o pide un build corregido.

## Anexo. Si algo falla

| Lo que pasa | Qué hacer |
| :--- | :--- |
| El revisor dice «Es el build de DESARROLLO» | Se tomó la carpeta `Builds/WebGL-Dev`. Compila con **CArm → Build WebGL para ArcoC** y usa `ArcoC/client/public/webgl`. |
| El revisor dice que el build no trae minijuegos que la plataforma da por listos | El build es de otro commit. Haz el build desde el mismo commit de la plataforma (parte A, paso 1). |
| «index.html pide archivos que no están en Build/» | La copia quedó a medias. Borra la carpeta y extrae el paquete otra vez. |
| «… no es Brotli válido» o `sha256sum -c` dice `FAILED` | Un archivo se dañó al copiarlo. Vuelve a copiar el paquete y compara su huella. |
| El revisor avisa de archivos que index.html no pide | Restos de un build anterior porque se copió encima. Borra la carpeta y extrae el paquete limpio. No es grave, solo ocupa espacio. |
| `No está …/index.html` | Le diste al revisor la carpeta de arriba. Debe ser la que tiene `index.html` y `Build/`. |
| En el navegador, el minijuego se queda cargando | Abre la consola del navegador (F12). Si ves errores de `Content-Encoding` o de descompresión, el build no se hizo con el menú de producción. Si no, recarga con Ctrl+F5. |
| El juego abre pero al terminar no aparece el puntaje en la plataforma | El build y la plataforma son de versiones distintas. Usa un build hecho desde el commit de la plataforma. |
