# Caza espacial

## Purpose

Usar los muebles y el movimiento real como parte del rastreo en realidad mixta.

## ADDED Requirements

### Requirement: Preparación de la zona
La aplicación SHALL reconocer el suelo y buscar al menos un paso lateral libre con cobertura reconocida. SHALL mostrar el estado del permiso, el suelo y el número de planos y muebles que entrega el visor. La confirmación MUST conservar el passthrough.

#### Scenario: Falta geometría
- **WHEN** se prepara un espacio sin cobertura o suelo válido
- **THEN** el panel indica si el visor todavía no entrega el mapa, si falta suelo cercano o si se debe buscar una cobertura con paso libre

#### Scenario: Un solo lado utilizable
- **WHEN** solo uno de los lados ofrece una ruta válida
- **THEN** la aplicación permite comenzar y reutiliza el paso en la última misión después de volver al punto inicial

#### Scenario: Solicitud de captura
- **WHEN** el jugador selecciona Escanear
- **THEN** la aplicación informa si el visor aceptó la solicitud y sigue mostrando los datos de geometría recibidos

### Requirement: Cobertura y movimiento
El encuentro SHALL cambiar de fase al alcanzar una posición distinta dentro de un tramo despejado. La cobertura real reconocida MUST ocultar al animal y detener el disparo.

#### Scenario: Cambio de ángulo
- **WHEN** el jugador avanza hasta el nuevo punto y tiene línea de visión
- **THEN** se abre una posibilidad de observar al animal desde ese ángulo

#### Scenario: Tiro obstruido
- **WHEN** el rayo cruza un collider de cobertura antes de alcanzar al animal
- **THEN** se informa del bloqueo y el animal no queda marcado
