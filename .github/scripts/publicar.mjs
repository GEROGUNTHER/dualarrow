// Sube un instalador a AppHub Cloud desde GitHub Actions. Uso: node publicar.mjs <app> <versión> <archivo>
// El trabajo necesita "permissions: id-token: write"; no hace falta ninguna clave guardada.
import { readFileSync } from "node:fs";
import { createHash } from "node:crypto";

const [app, version, archivo] = process.argv.slice(2);
const SITIO = process.env.APPHUB_SITIO || "https://apphub-remoto.apphubcloud.workers.dev";
const ENVIO = 8 * 1024 * 1024;
const esperar = (ms) => new Promise((r) => setTimeout(r, ms));

// GitHub da un permiso firmado que dura pocos minutos, así que se pide uno nuevo en cada paso.
async function permiso() {
  if (process.env.APPHUB_PERMISO_PRUEBA) return process.env.APPHUB_PERMISO_PRUEBA;
  const r = await fetch(process.env.ACTIONS_ID_TOKEN_REQUEST_URL + "&audience=apphub-cloud", {
    headers: { authorization: "Bearer " + process.env.ACTIONS_ID_TOKEN_REQUEST_TOKEN },
  });
  if (!r.ok) throw new Error("GitHub no dio el permiso: " + r.status);
  return (await r.json()).value;
}

async function pedir(metodo, paso, cuerpo) {
  let falla;
  for (let i = 0; i < 6; i++) {
    if (i) await esperar(i * 5000);
    try {
      const r = await fetch(`${SITIO}/publicar/${app}/${version}/${paso}`, { method: metodo, body: cuerpo, headers: { authorization: "Bearer " + (await permiso()) } });
      if (r.ok) return r.json();
      falla = new Error(`${metodo} ${paso}: ${r.status} ${await r.text()}`);
      if (r.status < 500 && r.status !== 429) break;
    } catch (e) { falla = e; }
  }
  throw falla;
}

// En el mismo Merge, Cloudflare puede tardar unos minutos en dejar lista la versión nueva del servicio.
async function esperarSitio() {
  for (let i = 0; ; i++) {
    const r = await fetch(SITIO + "/catalogo.json").catch(() => null);
    if (r?.ok) {
      const c = await r.json();
      if (app === "apphub" || c.apps.some((a) => a.slug === app)) return app === "apphub" ? c.hub.version : c.apps.find((a) => a.slug === app).version;
    }
    if (i >= 60) throw new Error("El servicio todavía no conoce esta app. Volvé a correr este trabajo cuando esté publicado.");
    await esperar(15_000);
  }
}

if ((await esperarSitio()) === version) {
  console.log(`${app} ${version} ya estaba publicada.`);
} else {
  const datos = readFileSync(archivo);
  let ya = false;
  for (let n = 0; n * ENVIO < datos.length && !ya; n++) ya = (await pedir("PUT", n, datos.subarray(n * ENVIO, (n + 1) * ENVIO))).yaEstaba;
  if (!ya) await pedir("POST", "fin", JSON.stringify({ tamano: datos.length, sha256: createHash("sha256").update(datos).digest("hex") }));
  console.log(`${app} ${version} publicada (${datos.length} bytes).`);
}
