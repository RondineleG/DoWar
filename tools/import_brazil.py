#!/usr/bin/env python3
"""Build the game map from the IBGE UF mesh, population series and municipal seats."""

import argparse
from collections import defaultdict
from itertools import pairwise
import json
import math
import sqlite3
from pathlib import Path


STATES = {
    11: ("RO", "Rondônia", -63, -11),
    12: ("AC", "Acre", -70, -9.3),
    13: ("AM", "Amazonas", -64.8, -4.5),
    14: ("RR", "Roraima", -61.3, 2.5),
    15: ("PA", "Pará", -52.7, -5.1),
    16: ("AP", "Amapá", -51.8, 1.9),
    17: ("TO", "Tocantins", -48.2, -9.5),
    21: ("MA", "Maranhão", -45.4, -5.1),
    22: ("PI", "Piauí", -42.6, -7.6),
    23: ("CE", "Ceará", -39.5, -5.5),
    24: ("RN", "Rio Grande do Norte", -36.5, -5.9),
    25: ("PB", "Paraíba", -36.2, -7.2),
    26: ("PE", "Pernambuco", -37.7, -8.3),
    27: ("AL", "Alagoas", -36.7, -9.6),
    28: ("SE", "Sergipe", -37.3, -10.8),
    29: ("BA", "Bahia", -41.6, -12.3),
    31: ("MG", "Minas Gerais", -44.4, -18.2),
    32: ("ES", "Espírito Santo", -40.6, -19.6),
    33: ("RJ", "Rio de Janeiro", -42.2, -22.1),
    35: ("SP", "São Paulo", -49.1, -22.5),
    41: ("PR", "Paraná", -51.5, -24.5),
    42: ("SC", "Santa Catarina", -50.4, -27.2),
    43: ("RS", "Rio Grande do Sul", -53.2, -29.8),
    50: ("MS", "Mato Grosso do Sul", -55, -20.4),
    51: ("MT", "Mato Grosso", -56.2, -13.5),
    52: ("GO", "Goiás", -51.1, -16),
    53: ("DF", "Distrito Federal", -47.8, -15.8),
}
REGIONS = [
    ("Norte", 180, 57), ("Nordeste", 869, 125), ("Sudeste", 843, 498),
    ("Sul", 347, 702), ("Centro-Oeste", 220, 397),
]
# Dois polos por região, associados à respectiva sede municipal no tabuleiro.
HUBS = {
    "1302603", "1501402", "2304400", "2927408", "3550308", "3304557",
    "4106902", "4314902", "5300108", "5002704",
}
# Chamadas externas mantêm as fichas costeiras e a do DF separadas.
LABEL_OFFSETS = {
    24: (38, -31), 25: (64, -3), 26: (75, 28), 27: (63, 54), 28: (48, 83),
    32: (46, 0), 33: (43, 28), 53: (25, -17),
}
WIDTH, HEIGHT = 1040, 742
FIRST_PARALLEL = math.radians(-5)
SECOND_PARALLEL = math.radians(-30)
N = (math.sin(FIRST_PARALLEL) + math.sin(SECOND_PARALLEL)) / 2
C = math.cos(FIRST_PARALLEL) ** 2 + 2 * N * math.sin(FIRST_PARALLEL)


def project(point):
    lon, lat = point
    radius = math.sqrt(C - 2 * N * math.sin(math.radians(lat))) / N
    angle = N * math.radians(lon + 54)
    return radius * math.sin(angle), radius * math.cos(angle)


def projected_pixels(points):
    projected = [project(point) for point in points]
    xmin = min(x for x, _ in projected)
    xmax = max(x for x, _ in projected)
    ymin = min(y for _, y in projected)
    ymax = max(y for _, y in projected)
    scale = min(760 / (xmax - xmin), 648 / (ymax - ymin))

    def pixel(point):
        x, y = project(point)
        return (WIDTH / 2 + (x - (xmin + xmax) / 2) * scale,
                HEIGHT / 2 + (y - (ymin + ymax) / 2) * scale)

    return pixel


def point_json(point):
    return dict(x=round(point[0], 1), y=round(point[1], 1))


def segment(a, b):
    return tuple(sorted((a, b)))


def area(ring):
    return abs(sum(a[0] * b[1] - b[0] * a[1] for a, b in pairwise([*ring, ring[0]]))) / 2


def deviation(point, start, end):
    dx, dy = end[0] - start[0], end[1] - start[1]
    length = dx * dx + dy * dy
    if not length:
        return math.dist(point, start)
    t = max(0, min(1, ((point[0] - start[0]) * dx + (point[1] - start[1]) * dy) / length))
    return math.dist(point, (start[0] + t * dx, start[1] + t * dy))


def simplify_line(points, tolerance):
    if len(points) <= 2:
        return points
    index, distance = max(
        ((i, deviation(point, points[0], points[-1])) for i, point in enumerate(points[1:-1], 1)),
        key=lambda entry: entry[1],
    )
    if distance <= tolerance:
        return [points[0], points[-1]]
    return simplify_line(points[:index + 1], tolerance)[:-1] + simplify_line(points[index:], tolerance)


def simplify_ring(ring, pixel, owners):
    if ring[0] == ring[-1]:
        ring = ring[:-1]
    if len(ring) <= 3:
        return [pixel(point) for point in ring]
    paths = [owners[segment(a, b)] for a, b in pairwise([*ring, ring[0]])]
    anchors = [index for index in range(len(ring)) if paths[index - 1] != paths[index]]
    if not anchors:
        anchors = [0, len(ring) // 2]
    result = []
    for start, end in pairwise([*anchors, anchors[0] + len(ring)]):
        arc = [ring[i % len(ring)] for i in range(start, end + 1)]
        reverse = arc[0] > arc[-1]
        if reverse:
            arc.reverse()
        simplified = simplify_line([pixel(point) for point in arc], 0.62)
        if reverse:
            simplified.reverse()
        result.extend(simplified[:-1])
    return result if len(result) >= 3 else [pixel(point) for point in ring]


def mesh(path):
    geometry = {}
    for feature in json.loads(path.read_text())["features"]:
        uf = int(feature["properties"]["codarea"])
        raw = feature["geometry"]
        polygons = [raw["coordinates"]] if raw["type"] == "Polygon" else raw["coordinates"]
        geometry[uf] = [[list(map(tuple, ring)) for ring in polygon] for polygon in polygons]
    if geometry.keys() != STATES.keys():
        raise ValueError("A malha não contém as 27 unidades federativas esperadas.")
    return geometry


def city_coordinates(path):
    with sqlite3.connect(f"{path.resolve().as_uri()}?mode=ro", uri=True) as db:
        records = db.execute(
            """SELECT CD_MUN, LONG_LOCALIDADE, LAT_LOCALIDADE
               FROM BR_localidades_2022
               WHERE CD_MUN = CD_LOCALIDADE AND CT_LOCALIDADE = 'Cidade'"""
        )
        return {code: (longitude, latitude) for code, longitude, latitude in records}


def build(args):
    geometry = mesh(args.mesh)
    owners = defaultdict(set)
    for uf, polygons in geometry.items():
        for polygon in polygons:
            for ring in polygon:
                for a, b in pairwise(ring):
                    if a != b:
                        owners[segment(a, b)].add(uf)
    neighbors = defaultdict(set)
    for adjacent in owners.values():
        for uf in adjacent:
            neighbors[uf].update(adjacent - {uf})

    pixel = projected_pixels(point for polygons in geometry.values() for polygon in polygons for ring in polygon for point in ring)
    coordinates = city_coordinates(args.cities)
    series = json.loads(args.population.read_text())[0]["resultados"][0]["series"]
    cities = defaultdict(list)
    for entry in series:
        value = entry["serie"][str(args.year)]
        if not value.isdecimal() or int(value) <= 500_000:
            continue
        city_id = entry["localidade"]["id"]
        cities[int(city_id[:2])].append(dict(
            name=entry["localidade"]["nome"].rsplit(" - ", 1)[0], population=int(value),
            location=point_json(pixel(coordinates[city_id])), logisticsHub=city_id in HUBS
        ))

    ids = {uf: index for index, uf in enumerate(STATES)}
    territories = []
    for uf, (code, name, lon, lat) in STATES.items():
        polygons = []
        for rings in geometry[uf]:
            boundary = simplify_ring(rings[0], pixel, owners)
            if area(boundary) < 1.7:
                continue
            polygon = dict(boundary=list(map(point_json, boundary)))
            holes = [simplify_ring(ring, pixel, owners) for ring in rings[1:]]
            if holes := [list(map(point_json, hole)) for hole in holes if area(hole) >= 1.5]:
                polygon["holes"] = holes
            polygons.append(polygon)
        if not polygons:
            raise ValueError(f"Nenhum polígono sobrevivente para {code}.")
        center = pixel((lon, lat))
        entry = dict(id=ids[uf], code=code, name=name, region=uf // 10 - 1,
                     neighbors=sorted(ids[neighbor] for neighbor in neighbors[uf]),
                     depot=any(city["logisticsHub"] for city in cities[uf]),
                     center=point_json(center), outline=[], geometry=polygons,
                     cities=sorted(cities[uf], key=lambda city: -city["population"]))
        if uf in LABEL_OFFSETS:
            dx, dy = LABEL_OFFSETS[uf]
            entry["marker"] = point_json((center[0] + dx, center[1] + dy))
        territories.append(entry)
    return dict(name="Brasil", width=WIDTH, height=HEIGHT, scenario=1, populationYear=args.year,
                regions=[dict(id=i, name=name, label=point_json((x, y))) for i, (name, x, y) in enumerate(REGIONS)],
                territories=territories)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mesh", type=Path, required=True)
    parser.add_argument("--population", type=Path, required=True)
    parser.add_argument("--cities", type=Path, required=True)
    parser.add_argument("--year", type=int, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    map_data = build(args)
    territories = map_data.pop("territories")
    # Keep the geographic asset compact and give each UF a separate line for revisions.
    header = json.dumps(map_data, ensure_ascii=False, separators=(",", ":"))[:-1]
    lines = ",\n".join("  " + json.dumps(territory, ensure_ascii=False, separators=(",", ":")) for territory in territories)
    args.output.write_text(f'{header},"territories":[\n{lines}\n]}}\n', encoding="utf-8")


if __name__ == "__main__":
    main()
