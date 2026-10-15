# Verificación de escritorio

Resultado: **LAB_CHECK_PASSED** (clasificacion-final-check.log).

Pruebas automatizadas de Play en Unity 6000.5.0f1 mediante LabBuilder.CreateAndCheck. El método reconstruye la escena de prueba y ejecuta la misma lógica de interacción que usa la actividad.

- Inicio sin visor, escena independiente y ajustes ocultos al empezar.
- Selección por rayo sobre una pieza, sin salto al coger y sin cambiar profundidad ni tamaño al arrastrar.
- Rechazo del receptor incorrecto.
- Clasificación de los seis paquetes utilizando el recorrido de arrastrar y soltar.
- Estado de tarea completada y reinicio completo del marcador y las piezas.
- Clics con raycast de interfaz para abrir/cerrar ajustes, cambiar navegación, giro y velocidad.
- Desplazamiento al punto izquierdo y vuelta al frontal.
- Comprobación del rig para detectar componentes con scripts ausentes y confirmar el proveedor de movimiento.
- Capturas en Preview: Inicio, Completado y Ajustes.

No se ha probado con un visor físico ni se ha generado un APK. Teletransporte, seguimiento de mandos y vibración necesitan validación en Quest. Unity Search puede generar una excepción de indexación al abrir; es ajena a las comprobaciones de la actividad.
