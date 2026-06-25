import { Routes } from '@angular/router';
import { BoardPage } from './board.page';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'board' },
  { path: 'board', component: BoardPage },
];
