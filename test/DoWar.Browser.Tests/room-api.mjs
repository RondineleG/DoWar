import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdtemp, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { setTimeout } from 'node:timers/promises';
import { createHash, randomUUID } from 'node:crypto';

const roomPath = await mkdtemp(join(tmpdir(), 'dowar-restart-'));
const base = `http://127.0.0.1:${process.env.DOWAR_TEST_PORT ?? 3002}`;
const root = fileURLToPath(new URL('../../src/Presentations/DoWar.Api/', import.meta.url));
let server;
const boot = async () => {
    server = spawn(process.env.DOWAR_DOTNET ?? 'dotnet', ['bin/Debug/net10.0/DoWar.Api.dll', '--urls', base], {
        cwd: root,
        stdio: ['ignore', 'ignore', 'inherit'],
        env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development', DoWar__RoomPath: roomPath }
    });
    for (let i = 0; i < 50; i++) {
        try { if ((await fetch(base + '/')).ok) return; } catch {}
        await setTimeout(180);
    }
    throw Error('servidor de verificação não iniciou');
};
const stop = async () => {
    if (!server || server.exitCode !== null) return;
    server.kill('SIGTERM');
    await once(server, 'exit');
};
const api = async (path, { token, body, post = body !== undefined } = {}) => {
    const response = await fetch(base + '/api/rooms' + path, {
        method: post ? 'POST' : 'GET',
        headers: { ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(body ? { 'Content-Type': 'application/json' } : {}) },
        body: body ? JSON.stringify(body) : undefined
    });
    return { status: response.status, body: response.status === 204 ? null : await response.json(), cache: response.headers.get('Cache-Control') };
};

try {
    const oldToken = 'F'.repeat(64);
    const oldLobby = {
        code: 'ANTIGA', capacity: 3, ruleVersion: 1, version: 3, deadline: new Date(Date.now() + 90_000),
        seed: 31, replaced: 0, botTurn: false, commands: [],
        members: [{ name: 'Ana', tokenHash: createHash('sha256').update(oldToken).digest('hex').toUpperCase() },
            { name: 'Bruno', tokenHash: createHash('sha256').update('B'.repeat(64)).digest('hex').toUpperCase() },
            { name: 'Clara', tokenHash: createHash('sha256').update('C'.repeat(64)).digest('hex').toUpperCase() }]
    };
    await writeFile(join(roomPath, 'ANTIGA.json'), JSON.stringify(oldLobby));
    await boot();
    const oldMatch = await api('/ANTIGA', { token: oldToken });
    assert.equal(oldMatch.body.room.game.map.name, 'Arquipélago de Orla');
    assert.equal(oldMatch.body.room.game.territories.length, 24);
    const first = (await api('/', { body: { name: 'Ana', capacity: 3 } })).body;
    const code = first.room.code;
    const guests = [first.token];
    for (const name of ['Bruno', 'Clara']) {
        const joined = await api(`/${code}/join`, { body: { name } });
        assert.equal(joined.status, 200);
        guests.push(joined.body.token);
    }
    assert.equal((await api(`/${code}`)).status, 401);
    assert.equal((await api(`/${code}/start`, { token: guests[1], post: true })).status, 403);
    const start = (await api(`/${code}/start`, { token: guests[0], post: true })).body.room;
    assert.equal(start.game.map.name, "Brasil");
    assert.equal(start.game.territories.length, 27);
    const players = await Promise.all(guests.map(token => api(`/${code}`, { token })));
    assert.equal(new Set(players.map(seat => seat.body.room.game.objective.name)).size, 3);
    assert.ok(players.every(seat => seat.cache === 'no-store'));
    const owner = start.game.activeSeat;
    const token = guests[owner];
    const land = start.game.territories.find(territory => territory.owner === owner);
    const order = { id: randomUUID(), expectedVersion: start.version,
        command: { kind: 0, target: land.id, amount: start.game.reinforcements } };
    const sent = await api(`/${code}/commands`, { token, body: order });
    assert.equal(sent.status, 200);
    const version = sent.body.room.version;
    assert.equal(version, start.version + 1);
    assert.equal(sent.body.room.game.territories[land.id].troops, land.troops + order.command.amount);
    const duplicate = await api(`/${code}/commands`, { token, body: order });
    assert.equal(duplicate.body.room.version, version);
    assert.equal((await api(`/${code}/commands`, {
        token, body: { ...order, command: { ...order.command, amount: 1 } }
    })).status, 422);
    assert.equal((await api(`/${code}/commands`, { token, body: { ...order, id: randomUUID() } })).status, 409);
    await stop();
    await boot();
    const restored = await api(`/${code}`, { token });
    assert.equal(restored.status, 200);
    assert.deepEqual(restored.body.room.game, sent.body.room.game);
    assert.equal(restored.body.room.version, version);
    assert.equal((await api(`/${code}?revision=${version}`, { token })).status, 204);
    assert.equal((await api(`/${code}/commands`, { token, body: order })).body.room.version, version);
    console.log('API: entrada privada, autorização do anfitrião, missão por vaga, versão de comando, deduplicação e recuperação após reinício.');
} finally {
    await stop();
    await rm(roomPath, { recursive: true, force: true });
}
