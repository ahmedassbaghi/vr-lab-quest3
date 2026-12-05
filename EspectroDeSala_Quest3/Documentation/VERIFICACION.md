# Verificación · Espectro de sala

Estado de entrega Windows/Quest · 3 de diciembre de 2026

## Resultado

- Proyecto Unity 6000.5.0f1 con perfiles Quest/Windows y dependencias fijadas.
- Compilación de simulación **Windows x64** correcta tras los cambios de granada y ADS. Salida: `../tmp/EspectroDemo/EspectroDeSala.exe`; log final: `../tmp/espectro-ads-centered-final.log`.
- La ejecución manual de Windows confirmó el arranque en modo claramente etiquetado como simulación, el control visible de ADS, el cambio de aumento de 1× a 2×, el lanzamiento de prueba de la granada y el feedback de fallo con distancia al perímetro.
- Compilación **Android ARM64 debug** correcta con Gradle. APK instalada en Quest 3: `../Entrega_Espectro_De_Sala/EspectroDeSala.apk` (69,029,345 bytes, 3 de diciembre de 2026 18:05). `aapt` y `apksigner` confirman paquete `com.sgi.espectrodesala`, SDK/target 34, firma v2 y actividad `MAIN/LAUNCHER` (`UnityPlayerGameActivity`). El manifiesto declara `com.oculus.permission.HAND_TRACKING` y `oculus.software.handtracking` opcional; contiene bibliotecas ARM64 y una sola `libopenxr_loader.so`. `adb install -r` devolvió `Success`, `am start -W` devolvió `Status: ok` y la actividad quedó reanudada. Quest confirma inicio de passthrough y MRUK, pero en esta sesión MRUK encontró **cero anclas de sala**; hay que usar «CAPTURAR SALA» y guardar el mapa de Quest antes de iniciar una actividad. Firma de depuración para pruebas, no publicación.
- La exportación Gradle se conserva en `../tmp/EspectroQuestGradle`. Antes se borraba en cada build, lo que forzaba recompilar IL2CPP/CMake; ahora el script reutiliza esa caché. En esta reparación, un `bee_backend` huérfano del primer intento bloqueó la segunda compilación; al limpiar ese proceso, el ensamblado incremental terminó en 27 s. La incidencia queda corregida en el flujo de build.
- ADB confirma instalación, arranque, passthrough y el intento de descubrimiento MRUK. No he confirmado aún visualmente dentro de las lentes la legibilidad del HUD, la captura de sala, el seguimiento de ambas manos ni las mecánicas físicas.

## Comprobaciones manuales Windows

| Recorrido | Evidencia observada |
| --- | --- |
| Inicio | Etiqueta “SIMULACIÓN · NO REPRESENTA LA CAPTURA DEL QUEST”. |
| Práctica | El clic al centro confirmó `point=(0.00, 1.08, 3.00)`; la diana de papel reaccionó y se reinició para repetir. |
| 2× | El botón de práctica cambió el HUD de 1× a 2×, mostró el visor circular y mantuvo la diana dentro del centro óptico. |
| Sala asimétrica | La secuencia con semilla `19371` fue `Wall, Wall, Floor, Furniture, Floor`; aparecieron las familias de pared, suelo y mobiliario. |
| Primera superficie | Un pulso al aparador se detuvo en `Aparador`, sumó un bloqueo y registró `mark=created`. |
| Esfera (prueba histórica) | Esa iteración anterior ya fue reemplazada por la granada de zona; sus rebotes no describen la versión actual. |
| Tiempos de ronda | En la ronda final se registró 1 acierto, 1 bloqueo y 4 omisiones; en el primer recorrido de secuencia se registraron 5 omisiones. Las transiciones ocurren en una ventana breve y no se usó como prueba completa de puntería de todos los estilos. |

## Dianas y oclusión

Las gráficas usan alpha y placas circulares; el modelo con textura de tarjeta rectangular ya no se renderiza. La zona puntuable es una cápsula en la silueta y una esfera en las placas. La transición de aparición desactiva el collider durante el movimiento y lo habilita al quedar expuesta. Las posiciones se clasifican por familia (`Wall`, `Floor`, `Furniture`) y consultan oclusión física. En el recorrido asimétrico, el primer blanco de mobiliario apareció tras el aparador y el disparo contra el aparador quedó bloqueado.

La ronda contiene cinco variantes: silueta de papel que cae y fragmenta; disco móvil lateral; popper que bascula; placa blindada que abre su escudo y deja un núcleo puntuable de 8,5 cm; y blanco emergente con 0,82 s de exposición en ciclos de 1,55 s. Señuelos holográficos se disuelven. La exposición emergente desactiva el collider mientras está oculta. La primera fase de blindaje cuenta el disparo y no da puntos; el núcleo requiere un segundo impacto preciso. Las nuevas variantes están implementadas pero todavía requieren una pasada visual de impacto por estilo; no atribuyo esa comprobación a capturas antiguas.

En Quest, las mallas/volúmenes MRUK reciben el shader de profundidad sin color para que el passthrough permanezca visible y el contenido virtual se ocluya con la geometría registrada. El shader se compiló para Windows; su composición y exactitud con malla real requieren el visor.

## Entrada, arma y sala

- El aim pose de Meta solo se acepta con validez y tracking activo; un salto angular mayor de 34° o un salto posicional superior a 22 cm reinicia la estabilización, exige 180 ms de aim estable y volver a soltar el gesto antes de armar otro disparo. La mano secundaria pellizca una granada cercana para sujetarla; la dominante pellizca cerca de su anilla y tira más de 10,5 cm para iniciar la espoleta; soltar la mano secundaria lanza con velocidad estimada por muestras.
- La carabina ficticia tiene acabado mate, piezas modulares, óptica tubular, retroceso visual amortiguado, destello y traza. La ruta de disparo/puntuación permanece separada de ese desplazamiento visual.
- La mira se monta ahora sobre el ocular del fusil: ADS requiere que la óptica llegue a 24 cm del ojo y quede alineada; aumenta progresivamente, y el aumento se cambia con pellizco secundario junto a la torreta o por 1×/2×/3× accesibles. La imagen de passthrough real permanece a escala 1×; el RenderTexture amplía contenido virtual y retícula.
- La **Granada de zona** extrae una anilla, arma espoleta de 3,2 s, permite lanzar y rebotar contra la geometría, y evalúa distancia a una zona visible anclada a la sala. En la pasada Windows mostró `FUERA DE ZONA · 2,7 m del perímetro`; verde confirma un acierto y rojo indica fallo. El pulso deja ondas visuales. Los tiros bloqueados también dejan marca y eco de impacto sobre el plano.
- **Relevo con granada** genera tres aros de secuencia sobre superficies expuestas. MRUK habilita High Fidelity Scene para usar GlobalMesh como oclusor y MeshCollider; si el dispositivo no entrega malla global, queda el respaldo de volúmenes y planos. La simulación Windows continúa usando exclusivamente proxies de prueba.
- El botón **Activar mira** elevó la carabina y mostró `MIRA ACTIVA · 1×`; el botón 2× cambió el HUD y la torreta visual. `V`, `1`/`2`/`3`, rueda, `G` y `H`/`P`/`T` quedan como atajos documentados. La interacción física y el render estéreo requieren comprobación posterior en Quest 3.

## Capturas

Capturas guardadas en `Documentation/Capturas/`; las imágenes numeradas 01–06 registran iteraciones previas de Windows:

- `01-menu-simulacion-final.png`: selección de sala y rifle.
- `02-optica-2x-impacto-practica.png`: óptica 2× y reacción de práctica.
- `03-impacto-diana-recortada.png`: diana recortada después del impacto.
- `04-lanzamiento-esfera-simulacion.png`: captura histórica de la antigua prueba de rebote; la esfera ya fue sustituida por la granada.
- `05-diana-detras-del-mobiliario.png`: diana aparecida junto al mobiliario registrado.
- `06-impacto-bloqueado-aula.png`: pulso bloqueado por geometría del aula.
- `07-menu-optica-retunada.png`: menú de una iteración previa a la pose de ADS centrada actual.
- `09-hud-contrarreloj-45s.png`: HUD legible con cuenta atrás, puntuación, arma, granada y acceso a mira.
- `10-cuchillo-seleccionado.png`: cuchillo equipado y estado de lanzamiento.
- `11-cuchillo-clavado-en-sala.png`: cuchillo clavado tras fallar, con indicación para acercarse y recuperarlo.

## HUD, contrarreloj y cuchillo

- El menú de escritorio se adapta al área disponible con desplazamiento cuando hace falta; los modos y las opciones quedan agrupados por separado. La barra activa se calcula según la resolución, divide el texto de estado y presenta modo, reloj, puntuación, arma, granada y pausa en filas independientes. El filtro de clic del HUD usa el mismo rectángulo que dibuja.
- En Quest el HUD se dibuja como panel espacial con texto 3D y explica los gestos en pantalla; la IMGUI de escritorio se desactiva en Android para evitar la banda vacía. Las etiquetas del menú se sitúan delante de cada botón y fuera de su escala local, para que no queden ocultas dentro de la geometría.
- Gestos mostrados en el HUD: mantener pulgar+índice levanta y apunta el fusil; pulgar+medio dispara; pellizcar con ambas manos pausa. El menú se selecciona apuntando a un botón y pellizcando pulgar+índice. La mano de apoyo pellizca junto al receptor para cambiar de arma.
- **Contrarreloj** es un modo de 45 s con oleadas rápidas y puntuación continua. La secuencia se renueva al resolver u omitir sus cinco apariciones; el reloj se conserva hasta cero y los resultados muestran la puntuación acumulada.
- El cuchillo es un Rigidbody con colisión continua, hoja, bisel, guarda y empuñadura. En escritorio `Q` cambia arma, clic lanza y `E` recoge el cuchillo clavado a menos de 1,25 m. En Quest, pellizco de apoyo junto al receptor alterna el arma; pellizco dominante lanza y pellizco cercano al mango recupera. Impactos con geometría hacen que el cuchillo permanezca clavado; no se teletransporta ni se duplica. Un impacto válido puntúa y activa la reacción visual de la diana.
- La rotación de arma y el cálculo de la óptica permanecen sin cambios; la contrarreloj habilita la misma ruta de ADS. La calibración del ojo, la trayectoria y la recuperación con manos deben medirse en Quest 3, porque esta máquina no dispone del visor conectado.

## Referencias comparadas

- Aim pose y gestos: [Unity XR Hands](https://docs.unity.cn/Packages/com.unity.xr.hands%401.2/manual/index.html), [Meta Unity Interaction SDK Samples](https://github.com/oculus-samples/Unity-InteractionSDK-Samples).
- Agarre, puntos de selección y lanzamiento: [XR Socket Interactors](https://github.com/Unity-Technologies/XR-Interaction-Toolkit-Examples/blob/main/Documentation/SocketInteractors.md), [Grab Interactables](https://github.com/Unity-Technologies/XR-Interaction-Toolkit-Examples/blob/main/Documentation/GrabInteractables.md) y [Meta Unity-InteractionSDK-Samples](https://github.com/oculus-samples/Unity-InteractionSDK-Samples). El cuchillo es una implementación propia con Rigidbody y colisión continua.
- Física de objetos lanzables: [Unity XR Interaction Toolkit Examples](https://github.com/Unity-Technologies/XR-Interaction-Toolkit-Examples) y [Meta MRUK scene data / BouncingBall](https://developers.meta.com/horizon/documentation/unity/unity-mr-utility-kit-manage-scene-data/).
- Colocación de aros en distintas superficies: [MRUK samples (Multi Spawn y Bouncing Ball)](https://github.com/ashtonk04/Unity-PassthroughSample) y [Scene API Guide de The World Beyond](https://github.com/oculus-samples/Unity-TheWorldBeyond/blob/main/Documentation/SceneAPIGuide.md).
- Variantes temporizadas/móviles de dianas: [Archer’s Challenge](https://github.com/SkS-GameDev/Archers-challenge) y [VR Physics Target Simulation](https://github.com/MirzaAmman582/VR-Physics-Target-Simulation). Se han usado como referencia de patrón y no se ha copiado código.
- Oclusión del passthrough con geometría de profundidad: [Meta Passthrough Occlusions](https://developers.meta.com/vr/documentation/unity/unity-customize-passthrough-passthrough-occlusions/) y [Unity-DepthAPI](https://github.com/oculus-samples/Unity-DepthAPI).
- Revisión de flujo de disparo: [Unity OpenVR Shooter Template](https://github.com/IJEMIN/Unity-OpenVR-Shooter-Template). Se usa aim pose Meta y pulso hitscan del proyecto, no el código del repositorio.
- Modelo CC0 de diana: [OpenGameArt · Target 3D Model](https://opengameart.org/content/target-3d-model); licencia local en `Assets/Espectro/Resources/Target/License.txt`.

## Pendiente antes de considerar la versión Quest lista

1. Confirmar visualmente el passthrough, permisos, carga/captura MRUK, malla de profundidad y ambas vistas en Quest 3.
2. Medir el pinzamiento con seguimiento bueno/perdido, agarre secundario, lanzamiento, óptica 2×, fotogramas a 72 Hz y falsos disparos.
3. Completar un impacto y revisar las reacciones visuales de los cinco estilos en sala real, tanto expuestos como detrás de objetos; probar ambos pasos del blindaje y la temporización de la diana emergente.
4. Probar los tres aros del relevo con sala escaneada, incluyendo orden, rebotes sobre muebles y reinicio/expiración.
