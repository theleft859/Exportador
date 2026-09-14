"""Regression against an isolated running API (no Worker). Uses only Python stdlib.
Set TEST_API_URL, TEST_API_KEY and TEST_WORKER_KEY. Never target production.
"""
import concurrent.futures
import json
import os
import unittest
import urllib.request
import urllib.error
import uuid
import subprocess
import time

BASE = os.environ.get('TEST_API_URL', 'http://localhost:5081')
API_KEY = os.environ['TEST_API_KEY']
WORKER_KEY = os.environ['TEST_WORKER_KEY']

def request(method, path, body=None, worker=False, headers=None):
    h = {'Content-Type': 'application/json', 'X-Worker-Key' if worker else 'X-API-Key': WORKER_KEY if worker else API_KEY}
    h.update(headers or {})
    req = urllib.request.Request(BASE + path, data=json.dumps(body).encode() if body is not None else None, headers=h, method=method)
    try:
        with urllib.request.urlopen(req, timeout=60) as response:
            data = response.read()
            return response.status, json.loads(data) if data else None
    except urllib.error.HTTPError as error:
        data = error.read()
        return error.code, json.loads(data) if data else None

class ApiRegression(unittest.TestCase):
    def test_lifecycle_concurrency_snapshot_security_and_audit(self):
        prefix = uuid.uuid4().hex
        project = dict(code=prefix, name='Regression', active=True, outputRoot='D:/regression', folderTemplate='{BATCH_ID}', fileNameTemplate='{RECORD_KEY}.pdf', indexSourceType='Internal', indexConnectionKey='', indexQuery='', ocrMode='DISABLED', ocrLanguage='spa', autoRotate=False, deskew=False, clean=False, compressionEnabled=False, compressionProfile='ebook', pdfAProfile='NONE', requirePdfAValidation=False, embedMetadata=True, embedXmp=False, metadataMapJson='{}', minCpuFreePercent=50, minRamFreePercent=50, maxWorkers=1, maxConcurrentJobsPerWorker=1, allowApiOverrides=True)
        status, p = request('POST', '/api/v1/projects', project)
        self.assertEqual(status, 201, p)
        pid = p['id']
        for i in range(3):
            status, result = request('POST', '/api/v1/index-records', dict(projectId=pid, batchId=prefix, recordKey=str(i), pageStart=2*i+1, pageEnd=2*i+2, metadata={}))
            self.assertEqual(status, 200, result)
        status, export = request('POST', '/api/v1/exports', dict(projectId=pid, batchId=prefix, sourcePdfPath='D:/sample.pdf'))
        self.assertEqual(status, 202, export)
        eid = export['id']
        # New project settings must not change options or resource rules of this export.
        changed = dict(project, ocrMode='ALWAYS', minRamFreePercent=100, maxWorkers=20, maxConcurrentJobsPerWorker=20)
        self.assertEqual(request('PUT', '/api/v1/projects/'+pid, changed)[0], 200)
        agents = [prefix+'-a', prefix+'-b']
        for a in agents:
            self.assertEqual(request('POST', '/api/v1/workers/register', dict(agentId=a, hostname='regression', version='test'), True)[0], 200)
        def lease(a, cpu=80, ram=80): return request('POST', '/api/v1/workers/lease', dict(agentId=a, cpuFreePercent=cpu, ramFreePercent=ram), True)
        self.assertEqual(lease(agents[0], 49, 80)[0], 204)
        self.assertEqual(lease(agents[0], 80, 49)[0], 204)
        with concurrent.futures.ThreadPoolExecutor(max_workers=16) as pool:
            results = list(pool.map(lease, agents*8))
        winners = [r for s,r in results if s == 200]
        self.assertEqual(len(winners), 1, results)
        self.assertEqual(sum(s == 204 for s,r in results), 15)
        job = winners[0]
        self.assertEqual(job['project']['ocrMode'], 'DISABLED')
        jobs = request('GET', f'/api/v1/exports/{eid}/jobs')[1]
        owner = next(j['leaseOwnerAgentId'] for j in jobs if j['id'] == job['jobId'])
        self.assertEqual(request('GET', f'/api/v1/exports/{eid}')[1]['status'], 'PROCESSING')
        self.assertEqual(request('POST', f"/api/v1/jobs/{job['jobId']}/retry", {})[0], 409)
        wrong = dict(agentId=owner, leaseToken=str(uuid.uuid4()))
        self.assertEqual(request('POST', f"/api/v1/workers/jobs/{job['jobId']}/renew", wrong, True)[0], 409)
        # Fail three times, then manual retry resets the exhausted counter.
        for attempt in range(3):
            status, result = request('POST', f"/api/v1/workers/jobs/{job['jobId']}/fail", dict(agentId=owner, leaseToken=job['leaseToken'], error='regression failure', retryable=True), True)
            self.assertEqual(status, 200, result)
            if attempt < 2:
                status, job = lease(owner)
                self.assertEqual(status, 200, job)
        self.assertEqual(result['status'], 'FAILED')
        self.assertEqual(result['attempts'], 3)
        old_token = job['leaseToken']
        status, retried = request('POST', f"/api/v1/jobs/{job['jobId']}/retry", {})
        self.assertEqual(status, 200, retried)
        self.assertEqual(retried['attempts'], 0)
        self.assertIsNone(retried['leaseToken'])
        status, job = lease(owner)
        self.assertEqual(status, 200)
        completion = dict(agentId=owner, leaseToken=job['leaseToken'], outputPath='D:/regression/result.pdf', sha256='A'*64, outputBytes=42)
        self.assertEqual(request('POST', f"/api/v1/workers/jobs/{job['jobId']}/complete", dict(completion, leaseToken=old_token), True)[0], 409)
        path = f"/api/v1/workers/jobs/{job['jobId']}/complete"
        with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
            complete_results = list(pool.map(lambda _: request('POST', path, completion, True), range(8)))
        self.assertTrue(all(s == 200 for s,r in complete_results), complete_results)
        self.assertEqual(request('POST', path, dict(completion, sha256='B'*64), True)[0], 409)
        self.assertEqual(request('POST', f"/api/v1/workers/jobs/{job['jobId']}/fail", dict(agentId=owner, leaseToken=job['leaseToken'], error='late failure', retryable=True), True)[0], 409)
        self.assertEqual(request('POST', f"/api/v1/jobs/{job['jobId']}/retry", {})[0], 409)
        # Finish remaining jobs as failures, then reopen a terminal export.
        for _ in range(2):
            status, job = lease(owner)
            self.assertEqual(status, 200)
            self.assertEqual(request('POST', f"/api/v1/workers/jobs/{job['jobId']}/fail", dict(agentId=owner, leaseToken=job['leaseToken'], error='terminal', retryable=False), True)[0], 200)
        terminal = request('GET', f'/api/v1/exports/{eid}')[1]
        self.assertEqual(terminal['status'], 'COMPLETED_WITH_ERRORS')
        self.assertIsNotNone(terminal['completedAtUtc'])
        self.assertEqual(request('POST', f"/api/v1/jobs/{job['jobId']}/retry", {})[0], 200)
        self.assertIsNone(request('GET', f'/api/v1/exports/{eid}')[1]['completedAtUtc'])
        # Force expiration only in the explicitly named isolated test database.
        if not os.environ.get('TEST_DATABASE', '').startswith('skaphe_regression_'):
            self.fail('Set an isolated TEST_DATABASE with prefix skaphe_regression_')
        status, leased = lease(owner)
        self.assertEqual(status, 200)
        job_id = str(uuid.UUID(leased['jobId']))
        subprocess.run([os.environ['TEST_PSQL'], '-h', '127.0.0.1', '-p', '5434', '-U', 'exporter', '-d', os.environ['TEST_DATABASE'], '-v', 'ON_ERROR_STOP=1', '-c', f'''UPDATE "ExportJobs" SET "LeaseUntilUtc" = NOW() - INTERVAL '1 second' WHERE "Id" = '{job_id}';'''], check=True, capture_output=True)
        expired = dict(agentId=owner, leaseToken=leased['leaseToken'])
        self.assertEqual(request('POST', f'/api/v1/workers/jobs/{job_id}/renew', expired, True)[0], 409)
        self.assertEqual(request('POST', f'/api/v1/workers/jobs/{job_id}/complete', dict(expired, outputPath='D:/result.pdf', sha256='A'*64, outputBytes=42), True)[0], 409)
        deadline = time.monotonic() + 40
        while time.monotonic() < deadline:
            reaped = next(j for j in request('GET', f'/api/v1/exports/{eid}/jobs')[1] if j['id'] == job_id)
            if reaped['status'] == 'PENDING': break
            time.sleep(.5)
        self.assertEqual(reaped['status'], 'PENDING')
        self.assertIsNone(reaped['leaseToken'])
        status, reassigned = lease(owner)
        self.assertEqual(status, 200)
        self.assertNotEqual(reassigned['leaseToken'], leased['leaseToken'])
        self.assertEqual(request('POST', f'/api/v1/workers/jobs/{job_id}/renew', expired, True)[0], 409)
        self.assertEqual(request('POST', f'/api/v1/workers/jobs/{job_id}/fail', dict(agentId=owner, leaseToken=reassigned['leaseToken'], error='test finished', retryable=False), True)[0], 200)
        self.assertEqual(request('GET', '/api/v1/projects', headers={'X-API-Key':'wrong'})[0], 401)
        self.assertEqual(request('POST', '/api/v1/projects', project, headers={'Origin':'https://evil.example'})[0], 403)
        self.assertEqual(request('POST', '/api/v1/projects', dict(project, code='bad', minRamFreePercent=101))[0], 400)
        self.assertEqual(request('POST', '/api/v1/projects', dict(project, code='bad', metadataMapJson='[]'))[0], 400)
        audit = request('GET', '/api/v1/audit')[1]
        self.assertTrue(any(x['resource'] == f'/api/v1/projects/{pid}' and x['action'] == 'PUT' for x in audit))
        # Disable this test project so later runs cannot pick its remaining job.
        self.assertEqual(request('DELETE', '/api/v1/projects/'+pid)[0], 204)

if __name__ == '__main__': unittest.main(verbosity=2)
