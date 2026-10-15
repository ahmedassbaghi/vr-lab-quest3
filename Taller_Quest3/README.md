# Taller de energía · versión intermedia

Repara una estación en una sola sala. La tarea combina instalación, orientación, ajuste de tamaño y control de presión. La estación permanece bloqueada hasta que se cumplen las condiciones; al activarla cambia el indicador y gira el ventilador.

## Abrir

Añade esta carpeta a Unity Hub y usa **Unity 6000.5.0f1**. Menú **PRÁCTICA → Abrir experiencia**, o **Assets/Scenes/Laboratorio.unity**. Pulsa **Play → Game**. Los modelos y la interfaz se generan al iniciar Play. Sin visor se activa el escritorio en unos dos segundos.

## Objetivo y solución

1. Instala la **batería** en el receptor 1.
2. Selecciona el **fusible**, gíralo **90° sobre Z** —seis pulsaciones de GIRAR +15° desde su orientación inicial— y suéltalo en el receptor 2.
3. Selecciona el **acople**, reduce su escala al **80%** —cuatro pulsaciones de TAMAÑO - desde su tamaño inicial— y suéltalo en el receptor 3.
4. Pulsa **VÁLVULA** dos veces desde el estado inicial para fijar la presión en **50%**. También puedes seleccionar la rueda 3D directamente.
5. Pulsa **ACTIVAR**. Las piezas sin ajustar o una presión distinta bloquean la activación.

Si una pieza queda sobre un receptor sin encajar, retírala y vuelve a soltarla después de ajustarla. El encaje solo se comprueba al soltar. REINICIAR restaura piezas, presión, marcador e indicador.

## Controles

- Escritorio: arrastrar y soltar con botón izquierdo. **E** gira 15°, rueda o TAMAÑO +/- ajusta la escala de la pieza seleccionada. Mientras arrastras se mantiene su profundidad y tamaño.
- **TAB / AJUSTES** abre o cierra el panel; comienza oculto. Selecciona movimiento continuo (**WASD**) o teletransporte/puntos de vista. FRENTE / IZQUIERDA / DERECHA permiten cambiar de posición sin caminar.
- Ajustes de velocidad: 0.5–2 m/s. En VR puedes elegir giro suave o pasos de 30°.
- Quest: agarra las piezas con los mandos, orienta y suelta en los receptores. Usa el rayo para los botones. En teletransporte apunta al suelo con el interactor del rig; en movimiento continuo utiliza el stick. La navegación se pausa mientras se sujeta una pieza.

La validación física con Quest está pendiente; no se incluye APK. Las pruebas de escritorio están documentadas en VERIFICACION.md.

## Relación con la práctica y alcance

Incluye entorno con varios objetos, selección y transformación, dos modos de navegación, configuración del usuario e interfaz 3D de control. La propia tarea requiere traslación, rotación y escalado, y la válvula modifica el estado de la aplicación. El feedback explica por qué una operación se rechaza.

Complejidad media: tres piezas y dos condiciones de activación. No hay mundo abierto, combate ni sistemas de inventario. La mecánica adicional respecto a Clasificación es la reparación por etapas con bloqueos y una respuesta visible al completar.

## Dependencias y autoría

Unity **6000.5.0f1**, Meta XR **205.0.0**, XR Interaction Toolkit **3.5.1**, Input System **1.19.0**, URP **17.3.0**. Las versiones completas están en Packages. Android Build Support con SDK/NDK y OpenJDK es necesario para compilar para Quest.

Desarrollado con asistencia de Codex, reutilizando el rig y recursos de la plantilla oficial. Los componentes de la actividad se crean con geometría de Unity. Se conservan los avisos de licencia originales. Para entregar la práctica hay que grabar el vídeo de funcionamiento.
