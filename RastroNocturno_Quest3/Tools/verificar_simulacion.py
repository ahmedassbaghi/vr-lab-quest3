"""Contrasta las tres misiones y el bloqueo por cobertura en el log del reproductor."""
from pathlib import Path
import re
import sys

text = Path(sys.argv[1]).read_text(encoding="utf-8", errors="replace")
results = re.findall(r"RASTRO_RESULT mission=(\d+) won=(\w+) marked=(\d+) shots=(\d+)", text)
expected = [("1", "True", "1"), ("2", "True", "1"), ("3", "True", "2")]
assert [row[:3] for row in results] == expected, results
assert re.findall(r"RASTRO_COVER mission=(\d+)", text) == ["1", "2", "3"]
marks = re.findall(r"RASTRO_MARK mission=(\d+) marked=(\d+) walked=(\w+) peek=(\w+)", text)
assert len(marks) == 4 and all(row[2:] == ("True", "True") for row in marks), marks
assert not re.search(r"(NullReferenceException:|InvalidOperationException:|Shader error)", text)
for mission, outcome, marked, shots in results:
    print(f"Misión {mission}: {marked} marcas, {shots} disparos, completada")
print("Cobertura comprobada en las tres misiones.")
