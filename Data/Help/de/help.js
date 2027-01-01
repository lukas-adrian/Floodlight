// Shows one chapter at a time and searches all of them. Without JavaScript everything is simply one long page.
const sections = [...document.querySelectorAll('section')];
const list = document.querySelector('nav ul'), search = document.querySelector('nav input'), results = document.getElementById('results');

const add = (parent, tag, text, href) => {
  const element = document.createElement(tag);
  element.textContent = text ?? '';
  if (href) element.href = href;
  parent.append(element);
  return element;
};

// Headings get a number of their chapter, so links to them keep working as long as the order does not change
for (const section of sections) section.querySelectorAll('h3').forEach((h, i) => h.id ||= `${section.id}-${i + 1}`);

sections.forEach((section, i) => {
  add(add(list, 'li'), 'a', section.querySelector('h2').textContent, '#' + section.id);
  const bar = add(section, 'div');
  bar.className = 'next';
  const before = sections[i - 1], after = sections[i + 1];
  add(bar, before ? 'a' : 'span', before && '◀ ' + before.querySelector('h2').textContent, before && '#' + before.id);
  add(bar, after ? 'a' : 'span', after && after.querySelector('h2').textContent + ' ▶', after && '#' + after.id);
});

function show() {
  const target = document.getElementById(decodeURIComponent(location.hash.slice(1)));
  const chapter = target?.closest('section') ?? sections[0];
  sections.forEach(s => s.classList.toggle('shown', s === chapter));
  results.hidden = true;
  list.querySelectorAll('ul').forEach(u => u.remove());
  for (const link of list.querySelectorAll('a')) {
    const isActive = link.hash === '#' + chapter.id;
    link.classList.toggle('active', isActive);
    if (!isActive) continue;
    const parts = document.createElement('ul');
    chapter.querySelectorAll('h3').forEach(h => add(add(parts, 'li'), 'a', h.textContent, '#' + h.id));
    link.after(parts);
  }
  document.title = chapter.querySelector('h2').textContent + ' – Floodlight Hilfe';
  if (target && target !== chapter) target.scrollIntoView(); else scrollTo(0, 0);
}

// A part is everything from one heading to the next
const parts = sections.flatMap(section => {
  const title = section.querySelector('h2').textContent;
  const found = [{ id: section.id, title, text: '' }];
  for (const element of section.children) {
    if (element.tagName === 'H3') found.push({ id: element.id, title: `${title}: ${element.textContent}`, text: '' });
    else if (element.tagName !== 'H2' && element.className !== 'next') found.at(-1).text += ' ' + element.textContent.replace(/\s+/g, ' ');
  }
  return found;
});

// Finds "Spielstände" with "Spielstand", too. The length stays the same
const plain = text => text.toLowerCase().replace(/[äöü]/g, c => ({ ä: 'a', ö: 'o', ü: 'u' })[c]);

function find() {
  const words = plain(search.value).split(/\s+/).filter(w => w.length > 1);
  if (!words.length) return show();
  const hits = parts.filter(p => words.every(w => plain(p.title + p.text).includes(w)))
    .sort((a, b) => words.some(w => plain(b.title).includes(w)) - words.some(w => plain(a.title).includes(w)));
  sections.forEach(s => s.classList.remove('shown'));
  results.hidden = false;
  results.replaceChildren();
  add(results, 'h2', hits.length ? `${hits.length} Treffer` : 'Nichts gefunden');
  for (const hit of hits) {
    const link = add(results, 'a', hit.title, '#' + hit.id), small = add(link, 'small');
    const at = Math.max(0, plain(hit.text).indexOf(words[0]));
    const piece = (at > 60 ? '… ' : '') + hit.text.slice(Math.max(0, at - 60), at + 140) + ' …';
    const word = plain(piece).indexOf(words[0]);
    if (word < 0) { small.textContent = piece; continue; }
    small.append(piece.slice(0, word));
    add(small, 'mark', piece.slice(word, word + words[0].length));
    small.append(piece.slice(word + words[0].length));
  }
}

search.addEventListener('input', find);
// The same address again changes nothing for the browser, but the results have to go
results.addEventListener('click', () => setTimeout(show));
list.addEventListener('click', () => { search.value = ''; setTimeout(show); });
addEventListener('hashchange', show);
document.body.classList.add('ready');
show();
