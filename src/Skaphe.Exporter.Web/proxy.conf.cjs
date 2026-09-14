// Local development only. The key stays in the Node process, never in browser storage.
const fs = require('node:fs');
const path = require('node:path');
const file = path.join(__dirname, '../Skaphe.Exporter.Api/appsettings.Local.json');
const config = fs.existsSync(file) ? JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '')) : {};
if (config.Security?.Mode !== 'Development' || !config.Security?.ApiKey) {
  throw new Error('El proxy requiere configuración local Development. Para Windows publique la consola en wwwroot de la API o configure su URL directa.');
}
module.exports = {
  '/api': {
    target: 'http://localhost:5080',
    changeOrigin: false,
    headers: { 'X-API-Key': config.Security.ApiKey }
  }
};
