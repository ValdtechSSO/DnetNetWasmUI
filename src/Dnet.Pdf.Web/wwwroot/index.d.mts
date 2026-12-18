export type Role = "viewer" | "reviewer" | "editor";
export type Change = { page: number } & (
    { action: "rotate" } |
    { action: "comment" | "add"; text: string } |
    { action: "replace"; before: string; text: string } |
    { action: "reply"; thread: number; text: string } |
    { action: "resolve" | "reopen"; thread: number }
);
export type Revision = Change & { number: number; author: string };
export interface Workspace {
    connect(author: string, role?: Role): MessagePort;
    close(): void;
}
export interface Client {
    read(): Promise<{ pages: number; role: Role; log: Revision[]; revision: number }>;
    /** First occurrence in 1–8 pages. Boxes are fractional left, top, right, bottom. */
    find(query: string, page: number, count?: number): Promise<{
        page: number | null; boxes: [number, number, number, number][]; revision: number;
    }>;
    render(page: number, scale?: number): Promise<Uint8Array>;
    save(): Promise<Uint8Array>;
    commit(expected: number, key: string, change: Change): Promise<number>;
    subscribe(fn: (revision: number) => void): () => void;
    close(): void;
}
export interface Panel {
    ready: Promise<void>;
    save(): Promise<Uint8Array>;
    dispose(): void;
}
export function createWorkspace(bytes: Uint8Array, options?: { readOnly?: boolean }): Promise<Workspace>;
export function connectClient(port: MessagePort): Client;
export function mountViewer(host: HTMLElement, port: MessagePort): Panel;
export function mountEditor(host: HTMLElement, port: MessagePort): Panel;
