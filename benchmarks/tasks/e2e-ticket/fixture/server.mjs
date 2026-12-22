import http from 'node:http';

let next = 1001;
const page = `<!doctype html><html lang="en"><title>Ticket desk</title>
<h1>Ticket desk</h1>
<form><label for="problem">Describe your problem</label><br>
<textarea id="problem" required></textarea><br><button>Submit ticket</button></form>
<p role="status"></p>
<h2 id="yours">Your tickets</h2><ul aria-labelledby="yours"></ul>
<script>
document.querySelector('form').addEventListener('submit', async (event) => {
  event.preventDefault();
  const problem = document.querySelector('#problem').value;
  const response = await fetch('/tickets', { method: 'POST', body: problem });
  const ticket = await response.json();
  document.querySelector('[role=status]').textContent = 'Ticket ' + ticket.id + ' created';
  const item = document.createElement('li');
  item.textContent = ticket.id + ': ' + problem;
  document.querySelector('ul').append(item);
});
</script></html>`;

http.createServer((request, response) => {
  if (request.method === 'POST' && request.url === '/tickets') {
    request.resume().on('end', () => setTimeout(() => {
      response.setHeader('content-type', 'application/json');
      response.end(JSON.stringify({ id: `TKT-${next++}` }));
    }, 300));
    return;
  }
  response.setHeader('content-type', 'text/html; charset=utf-8');
  response.end(page);
}).listen(4321);
