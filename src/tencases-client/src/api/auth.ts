import { post } from './client'

export interface LoginResponse {
  accessToken: string
  refreshToken: string
}

export const authApi = {
  login: (email: string, password: string) =>
    post<LoginResponse>('/auth/login', { email, password }),

  logout: (refreshToken: string) =>
    post<void>('/auth/logout', { refreshToken }),

  refresh: (refreshToken: string) =>
    post<LoginResponse>('/auth/refresh', { refreshToken }),
}
