import type { IOperationResult } from '@microsoft/cmr-apps/data'
import type { GraphUser_V1 } from '../generated/models/Office365UsersModel'

export type Person = GraphUser_V1 & { id: string }

export interface DirectoryApi {
  MyProfile_V2: (select?: string) => Promise<IOperationResult<GraphUser_V1>>
  Manager_V2: (id: string, select?: string) => Promise<IOperationResult<GraphUser_V1>>
  DirectReports_V2: (
    id: string,
    select?: string,
    top?: number,
  ) => Promise<IOperationResult<{ value: GraphUser_V1[] }>>
  UserProfile_V2: (id: string, select?: string) => Promise<IOperationResult<GraphUser_V1>>
}

const fields = 'id,displayName,givenName,surname,jobTitle,department,officeLocation,mail,userPrincipalName,businessPhones,mobilePhone'

async function request<T>(operation: Promise<T>): Promise<T> {
  let timer: ReturnType<typeof setTimeout> | undefined
  try {
    return await Promise.race([
      operation,
      new Promise<never>((_, reject) => {
        timer = setTimeout(() => reject(new Error('The directory did not respond within 30 seconds. Open the authenticated app using ms app dev, check the Office 365 Users connection, and try again.')), 30_000)
      }),
    ])
  } finally {
    clearTimeout(timer)
  }
}

function unwrap<T>(result: IOperationResult<T>, action: string): T {
  if (!result.success) {
    throw result.error ?? new Error(`Microsoft Entra could not ${action}.`)
  }
  if (result.data == null) {
    throw new Error(`Microsoft Entra returned no data while trying to ${action}.`)
  }
  return result.data
}

function person(user: GraphUser_V1): Person {
  if (!user || typeof user.id !== 'string' || !user.id.trim()) {
    throw new Error('A directory entry has no user ID. Ask your administrator to check the reporting hierarchy.')
  }
  return { ...user, id: user.id }
}

function isNotFound(error: unknown): boolean {
  return typeof error === 'object' && error !== null && 'status' in error && error.status === 404
}

export function errorMessage(error: unknown): string {
  if (typeof error === 'object' && error !== null && 'message' in error && typeof error.message === 'string') {
    return error.message
  }
  return 'The directory request failed. Check your connection and Office 365 Users permissions, then try again.'
}

export function fullName(user: GraphUser_V1): string {
  return user.displayName?.trim()
    || [user.givenName, user.surname].filter(Boolean).join(' ').trim()
    || user.mail
    || user.userPrincipalName
    || 'Name not provided'
}

export async function findLeader(api: DirectoryApi): Promise<Person> {
  let current = person(unwrap(await request(api.MyProfile_V2(fields)), 'load your profile'))
  const visited = new Set<string>()

  while (true) {
    if (visited.has(current.id)) {
      throw new Error('A circular manager relationship was found. Ask your administrator to correct it in Microsoft Entra.')
    }
    visited.add(current.id)
    let manager: IOperationResult<GraphUser_V1>
    try {
      manager = await request(api.Manager_V2(current.id, fields))
    } catch (error) {
      if (isNotFound(error)) return current
      throw error
    }
    // A missing manager is the expected end of the chain; permission and service errors are not.
    if (!manager.success && isNotFound(manager.error)) return current
    current = person(unwrap(manager, 'load a manager'))
  }
}

export async function directReports(api: DirectoryApi, id: string): Promise<Person[]> {
  const result = await request(api.DirectReports_V2(id, fields, 999))
  const page: { value: GraphUser_V1[]; '@odata.nextLink'?: string } =
    unwrap(result, 'load direct reports')
  if (!Array.isArray(page.value)) {
    throw new Error('Microsoft Entra returned an invalid direct-reports response. Please try again.')
  }
  if (page['@odata.nextLink'] || result.skipToken) {
    throw new Error('This team spans multiple directory pages. The Office 365 Users connector cannot read continuation pages here. Ask your administrator for a paginated Microsoft Graph connection to display this team completely.')
  }
  const users = page.value.map(person)
  if (new Set(users.map((user) => user.id)).size !== users.length || users.some((user) => user.id === id)) {
    throw new Error('Invalid or duplicate reporting relationships were returned. Ask your administrator to check Microsoft Entra.')
  }
  return users.sort((a, b) => fullName(a).localeCompare(fullName(b)))
}

export async function loadProfile(api: DirectoryApi, id: string): Promise<Person> {
  return person(unwrap(await request(api.UserProfile_V2(id, fields)), 'load this profile'))
}
