import { routes } from './pos-app.routes';
import { posSessionGuard } from './core/pos-session.guard';
import { PosLoginPage } from './features/login/pos-login.page';
import { CounterPage } from './features/counter/counter.page';

describe('standalone POS routes', () => {
  it('uses its own cashier sign-in and guarded counter page', () => {
    expect(routes[0]).toEqual({ path: 'login', component: PosLoginPage });
    expect(routes[1]).toEqual({
      path: '',
      component: CounterPage,
      canActivate: [posSessionGuard],
    });
  });
});
