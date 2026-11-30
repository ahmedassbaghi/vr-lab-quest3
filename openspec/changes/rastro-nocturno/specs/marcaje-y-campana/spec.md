# Marcaje y campaña

## Purpose

Ofrecer un encuentro de sigilo y precisión con fauna de aspecto naturalista y un lanzador virtual.

## ADDED Requirements

### Requirement: Lanzador con manos
El jugador SHALL poder apuntar con la mano dominante, estabilizar con la secundaria y disparar mediante una pinza nueva. El seguimiento perdido MUST cortar el disparo.

#### Scenario: Una sola activación
- **WHEN** se mantiene cerrada la pinza de disparo
- **THEN** se emite un solo marcador hasta que se abre y se repite la pinza

### Requirement: Selección con rayo en menú
El menú SHALL dibujar solo un rayo de mano a la vez y SHALL iluminar el botón apuntado. El jugador MUST poder seleccionar con una pinza nueva usando cualquiera de sus manos.

#### Scenario: Dos manos visibles
- **WHEN** ambas manos apuntan al panel
- **THEN** el menú muestra el rayo de la mano dominante y solo su botón apuntado puede activarse

### Requirement: Animal animado y reactivo
El lince SHALL ir de refugio a observación, cruce y retirada. El modelo SHALL incluir textura detallada y movimiento de cabeza y extremidades.

#### Scenario: Asomar y retirarse
- **WHEN** el animal se expone y termina su ventana
- **THEN** vuelve a ocultarse y prepara otro cruce si sigue sin marcar

### Requirement: Tres misiones y ajustes
La campaña SHALL escalar de un avistamiento a dos marcajes con cambio de cobertura. El jugador MUST poder ajustar dificultad y mano dominante y reiniciar.

#### Scenario: Avanzar de misión
- **WHEN** se cumple el objetivo de marcaje y movimiento
- **THEN** aparece un resultado con la opción de seguir

#### Scenario: Agotar el tiempo
- **WHEN** se agota la misión con objetivos pendientes
- **THEN** se ofrece reiniciar conservando los ajustes
