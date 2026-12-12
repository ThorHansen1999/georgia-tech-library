// Load test for the search service - proves the non-functional requirements:
//   * 1000 requests per minute (steady)
//   * a traffic spike at semester start (10x for a minute)
//   * 95% of searches answered in under 1 second
// The test FAILS (exit code != 0) if a threshold is broken.
//
// Run:  docker compose --profile loadtest run --rm k6
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Trend } from 'k6/metrics';

const LISTING_URL = __ENV.LISTING_URL || 'http://localhost:5001';
const SEARCH_URL = __ENV.SEARCH_URL || 'http://localhost:5003';
const USERNAME = __ENV.LOADTEST_USER || 'librarian';
const PASSWORD = __ENV.LOADTEST_PASSWORD || 'Passw0rd!';

const SUBJECTS = ['Calculus', 'Physics', 'Programming', 'Algorithms', 'Economics',
                  'Chemistry', 'Statistics', 'Biology', 'Databases', 'Networks'];
const BOOKS_PER_SUBJECT = 20;

// How long it took from "book added" (REST call returned) until it could be found by search.
const consistencyDelay = new Trend('eventual_consistency_ms', true);

export const options = {
  scenarios: {
    steady: {
      executor: 'constant-arrival-rate',
      rate: 1000, timeUnit: '1m',          // 1000 requests per minute
      duration: '2m',
      preAllocatedVUs: 20, maxVUs: 200,
    },
    semester_start: {
      executor: 'ramping-arrival-rate',
      startTime: '2m',
      startRate: 1000, timeUnit: '1m',
      stages: [
        { target: 10000, duration: '30s' }, // ramp to 10x
        { target: 10000, duration: '1m' },  // hold the spike
        { target: 1000, duration: '30s' },  // back to normal
      ],
      preAllocatedVUs: 50, maxVUs: 500,
    },
  },
  thresholds: {
    'http_req_duration{scenario:steady}': ['p(95)<1000'],
    'http_req_duration{scenario:semester_start}': ['p(95)<1000'],
    http_req_failed: ['rate<0.01'],
    checks: ['rate>0.99'],
  },
};

// ISBN-13 with a correct check digit (979-8 prefix, random body).
function randomIsbn() {
  let digits = '9798';
  for (let i = 0; i < 8; i++) digits += Math.floor(Math.random() * 10);
  let sum = 0;
  for (let i = 0; i < 12; i++) sum += Number(digits[i]) * (i % 2 === 0 ? 1 : 3);
  return digits + ((10 - (sum % 10)) % 10);
}

// Runs once before the test: adds books through the real API, then waits until search can see them.
export function setup() {
  const login = http.post(`${LISTING_URL}/api/auth/token`,
    JSON.stringify({ username: USERNAME, password: PASSWORD }),
    { headers: { 'Content-Type': 'application/json' } });
  if (login.status !== 200) throw new Error(`Login failed: ${login.status} ${login.body}`);
  const headers = { 'Content-Type': 'application/json', Authorization: `Bearer ${login.json('accessToken')}` };

  const runTag = `Run${Date.now()}`;  // unique word, so we can tell when THIS run's books are searchable
  const books = [];
  for (const subject of SUBJECTS) {
    for (let i = 1; i <= BOOKS_PER_SUBJECT; i++) {
      books.push({
        isbn: randomIsbn(),
        title: `${subject} Volume ${i} ${runTag}`,
        author: 'Load Test',
        condition: i % 2 === 0 ? 'New' : 'Used',
        price: 199.95,
        quantity: 1 + (i % 5),
      });
    }
  }

  const added = Date.now();
  for (let i = 0; i < books.length; i += 50) {
    const res = http.post(`${LISTING_URL}/api/listings`, JSON.stringify({ books: books.slice(i, i + 50) }), { headers });
    if (res.status !== 201) throw new Error(`Adding books failed: ${res.status} ${res.body}`);
  }

  // Eventual consistency: listing → warehouse → search happens asynchronously.
  for (let attempt = 0; attempt < 120; attempt++) {
    const res = http.get(`${SEARCH_URL}/api/books/search?q=${runTag}&pageSize=1`);
    if (res.status === 200 && res.json('total') >= books.length) {
      const ms = Date.now() - added;
      console.log(`All ${books.length} books searchable ${ms} ms after they were added`);
      return { consistencyMs: ms };
    }
    sleep(0.5);
  }
  throw new Error('Books did not show up in search within 60 seconds');
}

export default function (data) {
  if (data && data.consistencyMs !== undefined && __ITER === 0 && __VU === 1) {
    consistencyDelay.add(data.consistencyMs);
  }

  const subject = SUBJECTS[Math.floor(Math.random() * SUBJECTS.length)];
  // Mix of full words and prefixes, like real users typing
  const q = Math.random() < 0.5 ? subject : subject.substring(0, 4);
  const res = http.get(`${SEARCH_URL}/api/books/search?q=${encodeURIComponent(q)}&pageSize=20`, {
    tags: { name: 'search' },
  });

  check(res, {
    'status is 200': (r) => r.status === 200,
    'found books': (r) => r.status === 200 && r.json('total') > 0,
  });
}
