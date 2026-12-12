import assert from 'node:assert/strict'
import { test } from 'node:test'
import { directReports, findLeader, fullName, loadProfile } from '../src/directory.ts'

const ok = (data) => ({ success: true, data })
const failure = (status) => ({ success: false, error: { status, message: `Directory error ${status}` } })
const user = (id, displayName = id) => ({ id, displayName })

test('finds the leader by following the signed-in user manager chain', async () => {
  const managers = { employee: user('manager'), manager: user('leader') }
  const calls = []
  const root = await findLeader({
    MyProfile_V2: async () => ok(user('employee')),
    Manager_V2: async (id) => { calls.push(id); return managers[id] ? ok(managers[id]) : failure(404) },
  })
  assert.equal(root.id, 'leader')
  assert.deepEqual(calls, ['employee', 'manager', 'leader'])
})

test('only manager 404 means a root, not permission or service failures', async () => {
  for (const status of [401, 403, 429, 500]) {
    await assert.rejects(findLeader({
      MyProfile_V2: async () => ok(user('employee')),
      Manager_V2: async () => failure(status),
    }), { status })
  }
  assert.equal((await findLeader({
    MyProfile_V2: async () => ok(user('leader')),
    Manager_V2: async () => { throw { status: 404 } },
  })).id, 'leader')
  await assert.rejects(findLeader({
    MyProfile_V2: async () => failure(404),
  }), { status: 404 })
})

test('rejects manager cycles and missing directory IDs', async () => {
  await assert.rejects(findLeader({
    MyProfile_V2: async () => ok(user('a')),
    Manager_V2: async (id) => ok(user(id === 'a' ? 'b' : 'a')),
  }), /circular/)
  await assert.rejects(findLeader({
    MyProfile_V2: async () => ok({ displayName: 'No ID' }),
  }), /no user ID/)
})

test('a non-responsive connector produces an actionable error instead of loading forever', async (context) => {
  context.mock.timers.enable({ apis: ['setTimeout'] })
  const pending = assert.rejects(findLeader({
    MyProfile_V2: () => new Promise(() => {}),
  }), /30 seconds.*ms app dev/)
  context.mock.timers.tick(30_000)
  await pending
})

test('loads and sorts reports, and recognizes a leaf without inventing employees', async () => {
  const calls = []
  assert.deepEqual(await directReports({
    DirectReports_V2: async (...args) => { calls.push(args); return ok({ value: [user('z', 'Zoe'), user('a', 'Ada')] }) },
  }, 'leader'), [user('a', 'Ada'), user('z', 'Zoe')])
  assert.equal(calls[0][0], 'leader')
  assert.equal(calls[0][2], 999)
  assert.deepEqual(await directReports({ DirectReports_V2: async () => ok({ value: [] }) }, 'leaf'), [])
})

test('does not silently display incomplete or invalid teams', async () => {
  for (const response of [
    ok({ value: [], '@odata.nextLink': 'https://graph.microsoft.com/next' }),
    { ...ok({ value: [] }), skipToken: 'next' },
  ]) {
    await assert.rejects(directReports({ DirectReports_V2: async () => response }, 'leader'), /multiple directory pages/)
  }
  for (const data of [
    {},
    { value: [user('a'), user('a')] },
    { value: [user('leader')] },
    { value: [{ displayName: 'No ID' }] },
  ]) {
    await assert.rejects(directReports({ DirectReports_V2: async () => ok(data) }, 'leader'))
  }
  await assert.rejects(directReports({ DirectReports_V2: async () => failure(403) }, 'leader'), { status: 403 })
})

test('requests and preserves all required profile fields', async () => {
  const profile = {
    id: 'a', displayName: 'Ada Lovelace', jobTitle: 'Engineer',
    officeLocation: 'London', mail: 'ada@example.test',
    businessPhones: ['+44 20 0000 0000'], mobilePhone: '+44 7000 000000',
  }
  assert.deepEqual(await loadProfile({
    UserProfile_V2: async (id, fields) => {
      assert.equal(id, 'a')
      for (const field of Object.keys(profile)) assert.ok(fields.split(',').includes(field))
      return ok(profile)
    },
  }, 'a'), profile)
  await assert.rejects(loadProfile({ UserProfile_V2: async () => failure(403) }, 'a'), { status: 403 })
  assert.equal(fullName({ givenName: 'Ada', surname: 'Lovelace' }), 'Ada Lovelace')
  assert.equal(fullName({}), 'Name not provided')
})
