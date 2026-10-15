# Clasificación de paquetes · versión sencilla

Una tarea corta de logística: coloca seis paquetes en las bandejas que corresponden a su forma. Los cuadrados van a CUADRADOS y los cilindros a CILINDROS. No dependes solo del color para distinguirlos. Los aciertos se apilan en sus bandejas; los intentos incorrectos se indican sin completar la tarea.

## Abrir

Unity Hub → Add project from disk → selecciona esta carpeta. Usa **Unity 6000.5.0f1**. Abre **PRÁCTICA → Abrir experiencia**, o **Assets/Scenes/Laboratorio.unity**, y pulsa **Play → Game**. Los objetos se generan al iniciar Play. Sin visor, la vista de escritorio se activa tras unos dos segundos.

## Escritorio

- Arrastra una pieza con el botón izquierdo y suéltala cerca de la bandeja. El encaje ayuda a corregir la profundidad; no cambia la forma ni el destino correcto.
- **E** o GIRAR +15° gira la pieza seleccionada. La rueda y TAMAÑO +/- cambian su escala. No se escala mientras arrastras.
- **R / REINICIAR** inicia una tarea nueva y limpia el marcador.
- **TAB / AJUSTES** abre y cierra el panel. Empieza oculto.
- Elige movimiento continuo (**WASD**), o saltos mediante FRENTE / IZQUIERDA / DERECHA. Puedes elegir velocidad y giro suave o por pasos para VR.

## Quest

Usa un runtime XR activo o una compilación Android. Agarra las piezas con el agarre del mando y suéltalas en la bandeja. Puedes utilizar la interfaz 3D con el rayo. En modo teletransporte apunta al suelo con el interactor del rig; en movimiento continuo utiliza el stick. La navegación se pausa mientras manipulas una pieza. Las transformaciones también se pueden ajustar con los botones.

Las interacciones con visor físico quedan pendientes de validación; las comprobaciones de escritorio están en VERIFICACION.md. No se incluye APK.

## Relación con la práctica

- Entorno pequeño con seis objetos manipulables y dos destinos.
- Selección, traslación y ajustes de rotación y escala.
- Navegación continua y teletransporte con configuración de velocidad y giro; puntos de vista por selección.
- Interfaz 3D para cambiar modos y reiniciar el estado.
- Feedback textual, visual, sonoro y vibración preparada para los mandos.

La complejidad es baja: una tarea, dos categorías, sin niveles ni física de caída. Se prioriza una interacción fácil de explicar y repetir.

## Dependencias y autoría

Unity **6000.5.0f1**, Meta XR **205.0.0**, XR Interaction Toolkit **3.5.1**, Input System **1.19.0**, URP **17.3.0**. Las versiones completas están fijadas en Packages. Para compilar para Quest instala Android Build Support con SDK/NDK y OpenJDK.

Desarrollado con asistencia de Codex. Se reutilizan el rig y los recursos de la plantilla oficial; los modelos de la actividad se construyen con geometría de Unity. Las licencias de recursos de Unity/Meta se conservan. Para la entrega hay que grabar un vídeo del funcionamiento.
