import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { chromium } from 'playwright';

const url = process.env.DOWAR_URL ?? 'http://localhost:3000/';
const headlessArgs = ['--enable-webgl', '--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'];
const browser = await chromium.launch({ executablePath: process.env.DOWAR_CHROMIUM, args: headlessArgs });
const errors = [];
const map = JSON.parse(await readFile(new URL('../../src/Core/DoWar.Core/Maps/Brasil.json', import.meta.url)));

async function client(options) {
    const page = await browser.newPage(options);
    page.on('pageerror', error => errors.push(error.message));
    await page.goto(url);
    await page.getByRole('heading', { name: 'Brasil', exact: true }).waitFor();
    return page;
}

async function local() {
    const page = await client({ viewport: { width: 1440, height: 980 } });
    await page.locator('canvas.atlas-canvas').waitFor();
    await page.getByRole('button', { name: 'Aproximar mapa' }).click();
    assert.ok(await page.locator('.map-clip').evaluate(el => el.scrollWidth > el.clientWidth));
    await page.getByRole('button', { name: 'Restaurar zoom do mapa' }).click();

    const owners = await page.locator('.map-marker').evaluateAll(markers =>
        markers.map(marker => marker.getAttribute('aria-label').includes(', Você,')));
    const origin = map.territories.find(territory => owners[territory.id] && territory.neighbors.some(id => !owners[id]));
    const target = map.territories[origin.neighbors.find(id => !owners[id])];
    const markers = page.locator('.map-marker');
    const select = territory => markers.nth(territory.id).click();
    await select(origin);
    await page.getByRole('button', { name: 'Reforçar' }).click();
    await page.getByRole('heading', { name: 'Operações', exact: true }).waitFor();
    await select(target);
    await page.getByRole('button', { name: 'Atacar' }).click();
    await page.locator('.battle-score').first().waitFor();
    await page.getByRole('button', { name: 'Encerrar turno' }).click();
    await page.getByText('TURNO DO BOT').waitFor();
    await page.getByText('SEU TURNO').waitFor({ timeout: 30_000 });

    await page.getByRole('button', { name: 'Como jogar' }).click();
    await page.getByRole('dialog', { name: 'Como jogar' }).waitFor();
    await page.keyboard.press('Escape');
    await page.getByRole('dialog', { name: 'Como jogar' }).waitFor({ state: 'hidden' });
    await page.close();
}

async function fallbackAndHotSeat() {
    const page = await browser.newPage({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true });
    page.on('pageerror', error => errors.push(error.message));
    await page.addInitScript(() => {
        const getContext = HTMLCanvasElement.prototype.getContext;
        HTMLCanvasElement.prototype.getContext = function (type, ...args) {
            return type.startsWith('webgl') ? null : getContext.call(this, type, ...args);
        };
    });
    await page.goto(url);
    await page.getByRole('heading', { name: 'Brasil' }).waitFor();
    await page.getByRole('button', { name: 'Estados e DF', exact: true }).click();
    assert.equal(await page.locator('.territory-list-item').count(), 27);
    await page.getByRole('button', { name: 'Cidades', exact: true }).click();
    assert.equal(await page.locator('.city-list-item').count(), 49);
    await page.getByRole('button', { name: /Boa Vista.*500\.965/ }).waitFor();
    await page.getByRole('button', { name: /Brasília/ }).click();
    assert.ok(await page.locator('body').evaluate(el => el.scrollWidth <= innerWidth));
    await page.getByRole('button', { name: 'Nova partida' }).click();
    await page.getByRole('radio', { name: /Hot-seat/ }).check();
    await page.getByRole('dialog').getByRole('combobox', { name: 'Participantes' }).selectOption('3');
    await page.getByRole('button', { name: 'Iniciar partida' }).click();

    for (let turn = 0; turn < 36; turn++) {
        const handoff = page.getByRole('dialog', { name: 'Passe o dispositivo' });
        await handoff.waitFor();
        assert.equal(await page.getByText('Missão secreta', { exact: true }).count(), 0);
        await handoff.getByRole('button', { name: 'Assumir turno' }).click();
        await page.getByRole('button', { name: 'Reforçar' }).click();
        await page.getByRole('button', { name: 'Encerrar turno' }).click();
    }

    await page.getByRole('dialog', { name: 'A partida terminou empatada' }).waitFor();
    await page.getByRole('button', { name: 'Ver tabuleiro' }).click();
    assert.ok(await page.getByText('PARTIDA ENCERRADA', { exact: true }).isVisible());
    await page.close();
}

async function online() {
    const host = await client();
    const guest = await client();
    try {
        await host.getByRole('button', { name: 'Online', exact: false }).click();
        await host.getByLabel('Seu nome').fill('Anfitriã');
        await host.getByLabel('Vagas').selectOption('3');
        await host.getByRole('button', { name: 'Criar sala' }).click();
        const invite = host.getByRole('textbox', { name: 'Código para convidar' });
        await invite.waitFor();
        const code = await invite.inputValue();

        await guest.getByRole('button', { name: 'Online', exact: false }).click();
        await guest.getByRole('radio', { name: /Entrar na sala/ }).check();
        await guest.getByLabel('Seu nome').fill('Convidado');
        await guest.getByLabel('Código da sala').fill(code);
        await guest.getByRole('button', { name: 'Entrar', exact: true }).click();
        await host.getByText('Convidado', { exact: true }).waitFor();
        await host.getByRole('button', { name: 'Iniciar partida' }).click();
        for (const page of [host, guest]) await page.getByText(`Sala ${code}`, { exact: true }).waitFor();

        const active = await Promise.any([host, guest].map(async page => {
            await page.getByText('SEU TURNO', { exact: true }).waitFor({ timeout: 15_000 });
            return page;
        }));
        const other = active === host ? guest : host;
        await active.getByRole('button', { name: 'Reforçar' }).click();
        await other.getByText(/alocou/).first().waitFor();
        await other.reload();
        await other.getByText(`Sala ${code}`, { exact: true }).waitFor();
        await other.getByText(/alocou/).first().waitFor();
        await active.getByRole('button', { name: 'Encerrar turno' }).click();
        await other.getByText('SEU TURNO', { exact: true }).waitFor({ timeout: 15_000 });
    } finally {
        await host.close();
        await guest.close();
    }
}

try {
    await local();
    await fallbackAndHotSeat();
    await online();
    assert.deepEqual(errors, [], 'erros JavaScript no navegador');
    console.log('Chromium: WebGL, combate, bots, ajuda, hot-seat móvel sem WebGL até o empate e sala online com reconexão.');
} finally {
    await browser.close();
}
