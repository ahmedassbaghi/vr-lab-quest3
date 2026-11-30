# Rastro nocturno

## Context

La versión de escritorio recrea un laboratorio de observación con estanterías, cableado, luces puntuales y superficies de aspecto industrial. En Quest la habitación se obtiene de AR Foundation.

## Goals / Non-Goals

La dirección visual es naturalista. El disparo simula el marcado de fauna virtual y tiene fogonazo breve, impulso de la vista del lanzador y una confirmación de impacto. La práctica se concentra en un solo animal protagonista.

## Decisions

- Tres misiones: primer avistamiento y marcaje, cruce tras cambiar de ángulo y doble marcaje. El sigilo, el avance físico y la cobertura cambian la apertura de cada encuentro.
- El equipo de campo tiene lente, visor y brazos virtuales oscuros. En la build de escritorio el ratón apunta y WASD recorre el suelo.
- Separar entrada y cámara, detección de habitación, simulación de encuentro y presentación. Se adapta un modelo existente de lince con licencia CC0 y se conserva el crédito y la procedencia.
- Quest usa iluminación del animal y oclusión estática y por profundidad. El bloqueo mecánico usa colliders de la escena.
- Verificar por separado el vídeo de escritorio, la compilación Android y la aceptación física. La simulación no demuestra la precisión espacial ni el seguimiento real.

## Encuentros y criterio de éxito

| Misión | Encuentro | Éxito |
| --- | --- | --- |
| Primer rastro | El lince asoma a la izquierda después de que el jugador llegue a un segundo punto de vista. | Un marcaje durante la observación o el cruce. |
| Entre coberturas | El mismo objetivo abre una ventana más corta desde el lado derecho. | Un marcaje tras cambiar de ángulo. |
| Doble registro | El animal se retira tras el primer impacto y aparece por el lado contrario. | Dos marcajes separados por un desplazamiento. |

El emisor tiene tres cargas y una breve recarga. El HUD distingue cobertura, recarga, ventana válida y marcaje positivo. Un refinamiento de escena que invalide las posiciones obliga a preparar el lugar de nuevo. Perder las manos suspende el encuentro y desarma el disparo hasta una nueva pinza.

Los cambios de ángulo dependen de posiciones en el suelo y del desplazamiento del visor. La planificación comprueba que el jugador puede llegar a cada posición, que el lince queda oculto en el refugio y que los tramos hasta la salida están libres para su volumen.

## Evidencia de la práctica

| Criterio | Demostración en el visor |
| --- | --- |
| Reconocimiento de escena · 30 % | Preparar suelo y obstáculos. Mostrar que al cambiar la disposición cambia la ruta válida. |
| Manos · 30 % | Apuntar con una mano, estabilizar con la otra, disparar con pinza, recargar y provocar una interrupción de seguimiento. |
| Controles · 20 % | Ajustar mano dominante y dificultad. Reiniciar desde pausa. |
| Passthrough y oclusión · 10 % | Ver el entorno mientras un mueble tapa al lince y bloquea un disparo. |
| Cohesión · 10 % | Registrar un marcaje después de recorrer físicamente un tramo del espacio. |

## Risks / Trade-offs

Si la sala carece de cobertura útil, se informa y se ofrece preparar otra zona. Las pruebas en visor son necesarias para medir la estabilidad del reconocimiento y la ergonomía de los gestos.

El panel muestra el permiso y los datos que la aplicación recibe del mapa guardado. **Escanear** solicita al visor que abra su interfaz de captura. El panel conserva los recuentos cuando se vuelve a la aplicación.

La preparación prueba varias posiciones sin atravesar los obstáculos reconocidos. Si solo hay un paso lateral, la última misión exige volver al punto inicial y recorrerlo de nuevo. En el menú, el rayo de la mano activa se suaviza sobre el panel y el resaltado coincide con el botón que confirmará la pinza.
