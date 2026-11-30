# ¡Que suene la mesa!

Puzle musical de realidad mixta para Quest 3. Un pájaro mecánico suelta una canica. Su primer bote sobre un tablero real da el **do**. Ajusta el muelle para conseguir el **mi** y llevar la canica hasta la campana del **sol**.

## En Quest 3

1. Instala el APK con el visor en modo desarrollador. Abre **Orquesta de rebote** y concede acceso a los datos del espacio.
2. Activa el seguimiento de manos y apoya o deja los mandos. La pantalla de inicio marca los soportes reconocidos. Si faltan, usa **Capturar** para solicitar el configurador del visor y **Recargar** al regresar.
3. Apunta al marcador del soporte y haz pinza. **Cajas** alterna la visualización de los volúmenes reconocidos.
4. Apunta al asa del muelle, mantén la pinza para desplazarlo en el plano del recorrido y gira la muñeca para cambiar su inclinación. Suelta para fijarlo.
5. Abre una palma hacia arriba y pulsa los botones con la otra mano. **Canción** reproduce la referencia. **Lanzar** inicia un intento y **1× / ½×** ajusta el tiempo de vuelo. Tras dos fallos, alinea el muelle con la silueta verde.
6. **Repetir** conserva el ajuste. **Sala** vuelve a seleccionar soporte. Si cambias el mobiliario, vuelve a capturar la habitación.

Quest lee la captura de sala guardada. Las cajas pueden cubrir el hueco bajo los tableros. Cuando se emplea un plano horizontal, la oclusión se limita a su superficie.

## En el ordenador

Abre la carpeta del proyecto con Unity **6000.5.0f1** y carga `Assets/Rebote/OrquestaDeRebote.unity`. El modo Play usa dos tableros simulados con alturas y giros distintos. Selecciona uno con el ratón, arrastra el asa y gira con **Q/E** durante el arrastre. **Espacio** lanza, **T** alterna velocidad y **R** reproduce la partitura. El atril permanece visible en este modo.

Para compilar en Unity instala Android Build Support, SDK/NDK y OpenJDK. Selecciona Android antes de lanzar el método `ReboteBuild.Android` en modo batch. El APK se genera en la carpeta hermana `Entrega_Orquesta_De_Rebote`. El menú **Orquesta de rebote → Preparar escena** regenera la escena de arranque.

## Verificación física

- En una instalación limpia, deniega y luego concede el permiso. Comprueba el mensaje, la recarga y la captura desde Quest.
- Selecciona dos mesas giradas y de diferente altura. Activa los contornos, observa el contacto y mira la canica desde delante y desde un lateral para comparar la oclusión en ambos ojos.
- En una captura con plano apto y sin una caja asociada, completa una ronda sobre ese plano.
- Abre el atril con cada mano. Durante una pinza, oculta temporalmente la mano del visor y comprueba que el muelle vuelve a la pose confirmada.
- Consigue un fallo y una victoria en ambas velocidades. Interrumpe el seguimiento espacial durante un intento y comprueba el retorno a la selección. Graba en el visor una toma con selección de mesa, gesto, ensayo y resolución musical.
