# Verificacion de la primera version

Comprobado en Unity **6000.5.0f1**, con Meta XR SDK **205.0.0**.

- Importacion y compilacion de scripts completadas.
- Escena PrismaDemo guardada y seleccionada para la compilacion.
- Prueba en Play sin visor: se activa la vista local y se desactiva el XR Origin.
- Eventos de pulsacion de los botones AMBAR y CIAN: colores y estados correctos.
- Pulsaciones repetidas: el contador sigue aumentando.
- Captura del estado CIAN: Preview/PrismaDemo-Cyan.png.

La prueba automatizada envia eventos de clic a los botones dentro del EventSystem de Unity. No reproduce movimientos fisicos de mandos. El sonido y la vibracion quedan implementados; no se han verificado auditivamente ni en un visor real. No se ha generado un APK.

Los SDK y el editor emitieron avisos propios durante la inicializacion (por ejemplo, falta de runtime OpenXR al no haber visor y un error del indice de busqueda del editor); la prueba de la demo termino correctamente. No hay errores de compilacion de los scripts del proyecto.

## Jardin de recuerdos — 8 octubre 2026

Validado en una copia aislada con Unity 6000.5.0f1, sin cerrar el editor del usuario. Resultado: MEMORY_GARDEN_CHECK_PASSED.

Pruebas en Play: vista sin visor, raycast y clic de los botones de interfaz, rechazo de una solucion parcial, combinacion de posicion/orientacion/tamano/color, limites de escala, restauracion, reinicio y configuracion de navegacion. Capturas revisadas en Preview/MemoryGarden-Dormant.png y Preview/MemoryGarden-Restored.png.

MemoryGarden es ahora la primera escena de la lista de compilacion; PrismaDemo se conserva. No se ha generado un APK ni probado con un visor fisico. El SDK Meta produjo mensajes de MRUK durante el cierre del editor de validacion y Unity Search genero una excepcion de indexacion; las comprobaciones del jardin terminaron correctamente.

## Correccion del arrastre con raton

Comprobado en Play: clic sobre el cristal, ausencia de salto al cogerlo desde un punto distinto del centro, conservacion de la profundidad respecto a la camara y de la escala durante el movimiento, y encaje de posicion al soltar junto al receptor. Se bloquean rueda, movimiento y mirada mientras se arrastra. La camara inicial deja el cristal fuera del panel. Las comprobaciones anteriores del puzzle y reinicio tambien pasan (memory-drag-check-3.log).
