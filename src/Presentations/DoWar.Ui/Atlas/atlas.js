import {
    CanvasTexture, Color, LineBasicMaterial, LineSegments, Mesh,
    MeshBasicMaterial, OrthographicCamera, Raycaster, Scene, Shape, Path,
    ShapeGeometry, Vector2, Vector3, BufferGeometry, WebGLRenderer
} from 'three';

function makeRelief(width, height) {
    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    const ctx = canvas.getContext('2d');
    const image = ctx.createImageData(width, height);
    let entropy = 837235;
    const random = () => {
        entropy = (Math.imul(entropy, 1664525) + 1013904223) >>> 0;
        return entropy / 4294967296;
    };

    for (let y = 0; y < height; y++) {
        for (let x = 0; x < width; x++) {
            const i = (y * width + x) * 4;
            const bands = Math.sin(x / 24 + Math.cos(y / 18) * 2) * 8
                + Math.cos(y / 37 + Math.sin(x / 59) * 4) * 16;
            const shade = 206 + bands + (random() - .5) * 26;
            image.data[i] = shade;
            image.data[i + 1] = shade;
            image.data[i + 2] = shade * .97;
            image.data[i + 3] = 255;
        }
    }
    ctx.putImageData(image, 0, 0);

    for (let group = 0; group < 105; group++) {
        const x = random() * width;
        const y = random() * height;
        const stretch = 4 + random() * 11;
        ctx.lineWidth = .7;
        for (let line = 0; line < 10; line++) {
            const a = x + (random() - .5) * 44;
            const b = y + (random() - .5) * 23;
            ctx.strokeStyle = line % 2 ? '#8d88706a' : '#ede9d06a';
            ctx.beginPath();
            ctx.moveTo(a - stretch, b + 4);
            ctx.lineTo(a - stretch / 3, b - 2);
            ctx.lineTo(a, b - stretch / 2);
            ctx.lineTo(a + 4, b - 2);
            ctx.lineTo(a + stretch * .65, b + 4);
            ctx.stroke();
        }
    }
    return new CanvasTexture(canvas);
}

function territoryMesh(territory, map, relief) {
    const geographic = territory.geometry ?? [{ boundary: territory.outline }];
    const toPoints = ring => ring.map(point => new Vector2(point.x, -point.y));
    const outlines = [];
    const shapes = geographic.map(polygon => {
        const boundary = toPoints(polygon.boundary);
        const shape = new Shape(boundary);
        outlines.push(boundary);
        shape.holes = (polygon.holes ?? []).map(ring => {
            const hole = toPoints(ring);
            outlines.push(hole);
            return new Path(hole);
        });
        return shape;
    });
    const geometry = new ShapeGeometry(shapes);
    const vertices = geometry.getAttribute('position');
    const uv = geometry.getAttribute('uv');
    for (let i = 0; i < vertices.count; i++) {
        uv.setXY(i, vertices.getX(i) / map.width, 1 + vertices.getY(i) / map.height);
    }
    const mesh = new Mesh(geometry, new MeshBasicMaterial({ color: '#6f7770', map: relief }));
    mesh.userData.id = territory.id;

    const outlineSegments = outlines.flatMap(ring => ring.flatMap((point, index) => {
        const next = ring[(index + 1) % ring.length];
        return [new Vector3(point.x, point.y, 2), new Vector3(next.x, next.y, 2)];
    }));
    const line = new LineSegments(
        new BufferGeometry().setFromPoints(outlineSegments),
        new LineBasicMaterial({ color: '#202823', transparent: true, opacity: .95 })
    );
    return { mesh, line };
}

export function createAtlas(canvas, map, callbacks) {
    if (!canvas.getContext('webgl2', { alpha: true, antialias: true })) return null;

    const renderer = new WebGLRenderer({ canvas, alpha: true, antialias: true });
    renderer.setPixelRatio(Math.min(globalThis.devicePixelRatio || 1, 2));
    renderer.setClearColor('#162527', 0);
    const scene = new Scene();
    const camera = new OrthographicCamera(0, map.width, 0, -map.height, 1, 1000);
    camera.position.z = 100;
    const relief = makeRelief(map.width, map.height);
    const territories = map.territories.map(territory => territoryMesh(territory, map, relief));
    const meshes = territories.map(territory => territory.mesh);
    for (const { mesh, line } of territories) scene.add(mesh, line);

    const render = () => renderer.render(scene, camera);
    const observer = new ResizeObserver(() => {
        const width = canvas.clientWidth;
        const height = canvas.clientHeight;
        if (width && height) {
            renderer.setSize(width, height, false);
            render();
        }
    });
    observer.observe(canvas);

    const ray = new Raycaster();
    const pointer = new Vector2();
    const select = event => {
        const bounds = canvas.getBoundingClientRect();
        pointer.set((event.clientX - bounds.x) / bounds.width * 2 - 1,
            1 - (event.clientY - bounds.y) / bounds.height * 2);
        ray.setFromCamera(pointer, camera);
        const hit = ray.intersectObjects(meshes, false)[0];
        if (hit) callbacks.invokeMethodAsync('SelectFromCanvas', hit.object.userData.id).catch(() => {});
    };
    const contextLost = event => {
        event.preventDefault();
        callbacks.invokeMethodAsync('LoseAtlas').catch(() => {});
    };

    canvas.addEventListener('click', select);
    canvas.addEventListener('webglcontextlost', contextLost);

    return {
        update(colors, selected, origin, modes = []) {
            territories.forEach(({ mesh, line }, id) => {
                const mode = modes[id] ?? 0;
                const color = new Color(colors[id]).lerp(new Color('#1a2524'), .42);
                if (id === selected) color.lerp(new Color(colors[id]), .4);
                if (mode === 1) color.lerp(new Color('#d9604f'), .36);
                else if (mode === 2) color.lerp(new Color('#63b78f'), .32);
                else if (mode === 3) color.lerp(new Color('#d9b36a'), .2);
                else if (mode === 4) color.lerp(new Color('#39443f'), .68);
                mesh.material.color.copy(color);
                line.material.color.set(id === selected ? '#f9d88d'
                    : id === origin ? '#cdb27b'
                    : mode === 1 ? '#ff9d86'
                    : mode === 2 ? '#9adbb4'
                    : mode === 3 ? '#d9b36a'
                    : '#202823');
                line.renderOrder = id === selected ? 1 : 0;
            });
            render();
        },
        dispose() {
            observer.disconnect();
            canvas.removeEventListener('click', select);
            canvas.removeEventListener('webglcontextlost', contextLost);
            for (const { mesh, line } of territories) {
                mesh.geometry.dispose();
                mesh.material.dispose();
                line.geometry.dispose();
                line.material.dispose();
            }
            relief.dispose();
            renderer.dispose();
        }
    };
}
