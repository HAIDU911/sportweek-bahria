import { Link } from 'react-router-dom';
import { LayoutDashboard, LogIn, UserPlus } from 'lucide-react';
import { homeFor, useAuth } from '../lib/auth';
import { cx } from './ui';

/** The visitor's entry points. Signed out: Sign in + Register. Signed in: jump to their workspace. */
export function AuthCtas({ size, className, stacked }: { size?: 'sm'; className?: string; stacked?: boolean }) {
  const { status, user } = useAuth();
  if (status === 'authed' && user) return <div className={cx('row', className)}><Link className={cx('btn', size)} to={homeFor(user.role)}><LayoutDashboard size={14} />Open my workspace</Link></div>;
  return (
    <div className={cx(stacked ? 'stack' : 'row', className)} style={stacked ? { gap: 10 } : undefined}>
      <Link className={cx('btn ghost', size)} to="/login"><LogIn size={14} />Sign in</Link>
      <Link className={cx('btn', size)} to="/register"><UserPlus size={14} />Register</Link>
    </div>
  );
}
