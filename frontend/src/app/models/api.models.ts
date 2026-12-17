export interface LoginResponse {
  token: string;
  role: string;
}

export interface Employee {
  id?: string;
  fullName: string;
  position: string;
  department: string;
  salary: number;
}