const bridge = new WebScan();
const $ = (id) => document.getElementById(id);
const sourceOptions = { flatbed: 'flatbed', feeder: 'feeder', duplex: 'duplex' };

let scanners = [];
let pages = [];
let pdfUrl = null;
let scanning = false;

bridge.onclose = () => showOffline();

async function start() {
  setStatus('Connecting…');
  try {
    await bridge.connect();
    setStatus(`Connected, v${bridge.version}`, 'online');
    $('offline').hidden = true;
    $('controls').hidden = false;
    $('results').hidden = false;
    await loadScanners();
  } catch (error) {
    showOffline();
  }
}

function showOffline() {
  setStatus('Not running', 'offline');
  $('offline').hidden = false;
  $('controls').hidden = true;
  scanning = false;
  updateButtons();
}

function setStatus(text, state = '') {
  $('status').textContent = text;
  $('status').className = `status ${state}`;
}

function say(text, isError = false) {
  $('message').textContent = text;
  $('message').className = isError ? 'message error' : 'message';
}

async function loadScanners() {
  say('Looking for scanners…');
  $('refresh').disabled = true;
  try {
    const previous = $('scanner').value;
    scanners = await bridge.listScanners();
    $('scanner').replaceChildren(...scanners.map((s) => new Option(`${s.name} · ${s.driver.toUpperCase()}`, s.id)));
    if (scanners.some((s) => s.id === previous)) $('scanner').value = previous;
    else {
      const real = scanners.find((s) => s.driver !== 'virtual');
      if (real) $('scanner').value = real.id;
    }
    say(scanners.length ? `Found ${scanners.length} scanner${scanners.length === 1 ? '' : 's'}.` : 'No scanners found. Plug one in and press Refresh.');
    applyFeatures();
  } catch (error) {
    say(error.message, true);
  } finally {
    $('refresh').disabled = false;
    updateButtons();
  }
}

function applyFeatures() {
  const selected = scanners.find((s) => s.id === $('scanner').value);
  const features = selected && selected.features;
  for (const option of $('source').options) {
    const key = sourceOptions[option.value];
    option.disabled = !!(features && key && !features[key]);
  }
  if ($('source').selectedOptions[0]?.disabled) $('source').value = 'auto';
  $('showDriverUi').disabled = !selected || selected.driver !== 'twain';
}

async function scan() {
  const scannerId = $('scanner').value;
  if (!scannerId) return;

  scanning = true;
  updateButtons();
  say('Scanning…');

  const options = {
    dpi: Number($('dpi').value),
    colorMode: $('colorMode').value,
    source: $('source').value,
    format: $('format').value,
    pdf: $('pdf').checked,
    showDriverUi: $('showDriverUi').checked && !$('showDriverUi').disabled,
  };

  const firstNew = pages.length;
  try {
    const result = await bridge.scan(scannerId, options, {
      onPage: (page) => {
        addPage(page);
        say(`Scanning… ${pages.length - firstNew} page${pages.length - firstNew === 1 ? '' : 's'} so far`);
      },
    });

    if (result.pdf) {
      if (pdfUrl) URL.revokeObjectURL(pdfUrl);
      pdfUrl = URL.createObjectURL(result.pdf);
      $('downloadPdf').href = pdfUrl;
      $('downloadPdf').hidden = false;
    }

    const count = result.pages.length;
    say(`Done: ${count} page${count === 1 ? '' : 's'}${result.saved ? ', a copy was saved on this PC' : ''}.`);
  } catch (error) {
    say(error.message, true);
  } finally {
    scanning = false;
    updateButtons();
  }
}

function addPage(page) {
  pages.push(page);

  const link = document.createElement('a');
  link.href = page.url;
  link.target = '_blank';
  link.rel = 'noopener';

  const image = document.createElement('img');
  image.src = page.url;
  image.alt = `Scanned page ${pages.length}`;
  image.loading = 'lazy';
  link.append(image);

  const caption = document.createElement('figcaption');
  caption.textContent = `Page ${pages.length} · ${page.width}×${page.height} · ${page.dpi} dpi`;

  const figure = document.createElement('figure');
  figure.append(link, caption);
  $('pages').append(figure);

  $('summary').textContent = `${pages.length} page${pages.length === 1 ? '' : 's'}`;
  updateButtons();
}

function downloadAll() {
  pages.forEach((page, i) => {
    const link = document.createElement('a');
    link.href = page.url;
    link.download = `page-${String(i + 1).padStart(3, '0')}.${page.mimeType === 'image/png' ? 'png' : 'jpg'}`;
    document.body.append(link);
    link.click();
    link.remove();
  });
}

function clearPages() {
  pages.forEach((page) => URL.revokeObjectURL(page.url));
  pages = [];
  if (pdfUrl) URL.revokeObjectURL(pdfUrl);
  pdfUrl = null;
  $('downloadPdf').hidden = true;
  $('pages').replaceChildren();
  $('summary').textContent = 'No pages yet';
  say('');
  updateButtons();
}

function updateButtons() {
  $('scan').disabled = scanning || !$('scanner').value;
  $('cancel').disabled = !scanning;
  $('refresh').disabled = scanning;
  $('downloadAll').disabled = scanning || pages.length === 0;
  $('clear').disabled = scanning || pages.length === 0;
}

$('retry').addEventListener('click', start);
$('refresh').addEventListener('click', loadScanners);
$('scanner').addEventListener('change', applyFeatures);
$('scan').addEventListener('click', scan);
$('cancel').addEventListener('click', () => bridge.cancel());
$('downloadAll').addEventListener('click', downloadAll);
$('clear').addEventListener('click', clearPages);

start();
