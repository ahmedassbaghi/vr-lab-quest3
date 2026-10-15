# Verificacion

Probado en Unity 6000.5.0f1 mediante SlingshotBuilder.CreateAndCheck. Resultado: SLINGSHOT_CHECK_PASSED.

- Inicio de Play sin visor y activacion de controles de escritorio.
- No se dispara sin municion.
- Clic de interfaz con raycast sobre CARGAR, REPONER BOTELLA y REINICIAR.
- Un tiron insuficiente conserva la bola y no suma un disparo.
- La tension se limita a 0.65 m y produce una velocidad maxima de 17 m/s.
- Soltar consume una bola y genera exactamente un proyectil.
- Disparo balistico con gravedad: colision fisica con la botella, un acierto y desplazamiento de la botella fuera de la tabla.
- Reponer conserva disparos/aciertos; reiniciar limpia la sesion.
- Capturas revisadas: Preview/Campo-de-tiro.png y Preview/Botella-derribada.png.

La prueba de punteria automatizada calcula una direccion balistica y usa la misma carga/tension/disparo del juego. Los controles con mandos y la carga manual de bolas quedan pendientes de prueba en un visor fisico. No se ha generado un APK.

Unity Search produjo una excepcion de indexacion y Meta MRUK mensajes al cerrar el editor de pruebas. No impidieron completar las comprobaciones del minijuego.

## Niveles, navegacion y paneles — 10 octubre 2026

Validado en una copia aislada sin cerrar ni modificar la escena abierta en el editor del usuario. Resultado: SLINGSHOT_CHECK_PASSED y SLINGSHOT_SETTINGS_CHECK_PASSED (tmp/slingshot-settings-check-4.log).

Comprobado por raycast y callbacks de botones: ajustes ocultos al inicio, apertura/cierre, movimiento continuo y teletransporte, giro suave, velocidad, tres puestos, ocultacion de trayectoria, ayuda y seleccion de los tres niveles. El disco y la esfera cambian su posicion fisica durante Play. Las pruebas anteriores de disparo, impacto, reposicion y reinicio siguen pasando.

Capturas de interfaz revisadas con el panel abierto y cerrado. El boton Ajustes permanece accesible al cerrar el panel. La prueba fisica con Quest y sus mandos sigue pendiente; las pruebas de seleccion/configuracion se realizaron en escritorio.
