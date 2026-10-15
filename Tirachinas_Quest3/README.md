# Tirachinas: campo de tiro

Proyecto separado del jardin. Primera version: cargar una bola, apuntar, tensar y soltar para derribar una botella colocada sobre una tabla. La bola usa gravedad y colisiones; la potencia depende de cuanto se estira la goma.

## Abrir

1. Unity Hub > Projects > Add > Add project from disk.
2. Selecciona `C:\Users\yosoy\Documents\ChatGPT\VR LAB\Tirachinas_Quest3`.
3. Abre con **Unity 6000.5.0f1**.
4. La escena se abre automaticamente al iniciar el editor. Tambien puedes usar **TIRACHINAS > Abrir campo de tiro**, o abrir **Assets > Scenes > Tirachinas**.
5. Pulsa **Play** y selecciona **Game**. El campo se genera al iniciar Play. Sin visor se activa la vista de escritorio tras unos dos segundos.

## Raton y teclado

- **C**, o **CARGAR**: coloca una bola en la bolsa.
- Mueve el raton sobre la zona de juego para apuntar. La linea muestra la trayectoria prevista; la gravedad hace caer la bola. Apunta algo por encima de la botella.
- Manten pulsado el boton izquierdo y baja el raton para tensar. La direccion queda fijada al empezar a tirar. El indicador muestra la tension.
- Suelta el boton para disparar. Un tiron muy corto no dispara ni consume la bola.
- **R**, o **REPONER OBJETIVO**: vuelve a colocar la botella conservando los contadores.
- **REINICIAR**: limpia las bolas y reinicia los contadores.

El raton debe estar dentro de Game. Los botones de interfaz no disparan el tirachinas.

## Ajustes y niveles

Pulsa **AJUSTES**, o **Tab** en escritorio, para abrir o cerrar la configuracion. El panel empieza oculto. El marcador y las acciones principales permanecen accesibles. Los textos se agrupan en tarjetas con titulos, jerarquia y fondo para mejorar el contraste.

- **Nivel 1 — botella fija:** aprender la carga y la punteria.
- **Nivel 2 — disco movil:** se desplaza horizontalmente; dispara anticipando su recorrido.
- **Nivel 3 — esfera oscilante:** objetivo pequeno que se mueve en horizontal y vertical.

El boton de nivel recorre los tres. Cambiar de nivel repone el objetivo y conserva el marcador. **R** y REPONER OBJETIVO reponen el objetivo del nivel actual.

Hay tres puestos de tiro: **3 m**, **5.7 m** y **7.5 m** medidos desde la horquilla al plano del objetivo. Suelta el tirachinas y la bolsa antes de cambiar de puesto. La bandeja de bolas acompana el cambio de puesto.

Puedes elegir **teletransporte** o **movimiento continuo**, giro suave o por pasos de 30 grados, y velocidad entre 0.5 y 2 m/s. En VR, usa el rayo de teletransporte sobre el suelo en ese modo; en movimiento continuo usa el stick del rig. En escritorio, los botones de puesto hacen los saltos y **WASD** mueve la vista en modo continuo. Mientras tensas se pausa la navegacion.

La trayectoria y la ayuda inferior se pueden ocultar por separado. Ocultar ajustes no cambia la dificultad ni las preferencias.

## Quest / mandos

Con un visor y un runtime XR activo, se usa el rig de la plantilla del aula.

1. Sujeta el mango del tirachinas con el agarre de una mano.
2. Coge una bola de la bandeja con la otra, acercala a la bolsa y sueltala. Tambien puedes usar el boton CARGAR del panel.
3. Coge la bolsa, tira hacia atras, orienta la horquilla hacia la botella y suelta la bolsa.
4. Usa REPONER OBJETIVO en el panel para repetir.

La tension maxima efectiva es de 0.65 m. No es necesario tirar mas lejos. La interaccion con mandos requiere una prueba con las Quest fisicas; no se ha generado un APK.

## Versiones

Unity **6000.5.0f1**, Meta XR **205.0.0**, XR Interaction Toolkit **3.5.1**, Input System **1.19.0**, URP **17.3.0**. Se conservan las dependencias y ajustes XR/Android del proyecto del aula. Este minijuego no necesita los paquetes opcionales Unity AI Assistant e Inference.

Los modelos son compuestos de geometria creada en Unity, sin descargas de modelos externos. Incluye tres niveles seleccionables; no incluye rotura de malla ni rondas cronometradas.

Creado con asistencia de Codex. La logica esta en Assets/Scripts/SlingshotRange.cs y la escena en Assets/Scenes/Tirachinas.unity.
